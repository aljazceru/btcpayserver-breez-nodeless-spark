using System;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using BTCPayServer.Data;
using BTCPayServer.Services.Invoices;
using BTCPayServer.Services.Stores;
using BTCPayServer.Services.Wallets;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NBitcoin;
using NBXplorer.DerivationStrategy;
using Newtonsoft.Json.Linq;

namespace BTCPayServer.Plugins.BreezSpark;

public class StoreWalletTreasury(
    StoreRepository stores,
    BTCPayWalletProvider wallets,
    ExplorerClientProvider explorers,
    ApplicationDbContextFactory dbFactory,
    IServiceProvider services,
    ILogger<StoreWalletTreasury> logger)
{
    private const string PendingSetting = "BreezSparkStoreWalletSweep";
    private const string Comment = "Treasury sweep from this store's BreezSpark Lightning wallet";

    public async Task<string?> GetWalletError(string storeId)
    {
        var (wallet, derivation) = await GetWallet(storeId);
        if (wallet is null || derivation is null)
            return "Configure a BTC on-chain wallet for this store first.";

        // The BreezSpark client currently connects to mainnet.
        return wallet.Network.NBitcoinNetwork == Network.Main
            ? null
            : "This store's BTC wallet must be on mainnet to receive BreezSpark sweeps.";
    }

    private async Task<(BTCPayWallet? Wallet, DerivationStrategyBase? Derivation)> GetWallet(string storeId)
    {
        var store = await stores.FindStore(storeId);
        var handlers = services.GetRequiredService<PaymentMethodHandlerDictionary>();
        return (wallets.GetWallet("BTC"), store?.GetDerivationSchemeSettings(handlers, "BTC")?.AccountDerivation);
    }

    internal async Task<StoreWalletDestination> Reserve(string storeId)
    {
        var (wallet, derivation) = await GetWallet(storeId);
        if (wallet is null || derivation is null || wallet.Network.NBitcoinNetwork != Network.Main)
            throw new InvalidOperationException("A mainnet BTC on-chain wallet must be configured for this store.");

        var reservation = await wallet.ReserveAddressAsync(storeId, derivation, "breezspark-treasury");
        return new StoreWalletDestination(reservation.Address.ToString(), derivation.ToString());
    }

    internal Task<PendingStoreWalletSweep?> GetPending(string storeId) =>
        stores.GetSettingAsync<PendingStoreWalletSweep>(storeId, PendingSetting);

    internal async Task<bool> TryBegin(string storeId, PendingStoreWalletSweep sweep)
    {
        await using var db = dbFactory.CreateContext();
        return await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "StoreSettings" ("StoreId", "Name", "Value")
            VALUES ({storeId}, {PendingSetting}, {JsonSerializer.Serialize(sweep)}::jsonb)
            ON CONFLICT ("StoreId", "Name") DO NOTHING
            """) == 1;
    }

    internal async Task RemovePending(string storeId, string attemptId)
    {
        await using var db = dbFactory.CreateContext();
        await RemovePending(db, storeId, attemptId);
    }

    private static Task<int> RemovePending(ApplicationDbContext db, string storeId, string attemptId) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM "StoreSettings"
            WHERE "StoreId" = {storeId} AND "Name" = {PendingSetting} AND "Value" ->> 'AttemptId' = {attemptId}
            """);

    internal async Task Reconcile(CancellationToken cancellationToken)
    {
        var pending = await stores.GetSettingsAsync<PendingStoreWalletSweep>(PendingSetting);
        if (pending.Count == 0)
            return;

        var explorer = explorers.GetExplorerClient("BTC");
        var wallet = wallets.GetWallet("BTC");
        if (explorer is null || wallet?.Network.NBitcoinNetwork != Network.Main)
            return;

        foreach (var (storeId, sweep) in pending)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (sweep is null)
                continue;

            try
            {
                // Query the original wallet even if the store's settings have since changed.
                // Include spent outputs so a receipt can still be found after downtime.
                var derivation = explorer.Network.DerivationStrategyFactory.Parse(sweep.Destination.Derivation);
                var script = BitcoinAddress.Create(sweep.Destination.Address, Network.Main).ScriptPubKey;
                var transactions = await explorer.GetTransactionsAsync(derivation, sweep.SubmittedAt.AddMinutes(-5),
                    cancellation: cancellationToken);
                var receipt = transactions.ConfirmedTransactions.Transactions.FirstOrDefault(tx =>
                    tx.Outputs.Any(output => output.ScriptPubKey == script &&
                                             output.Value is Money value && value.Satoshi == sweep.AmountSats));
                if (receipt is null)
                    continue;

                var walletId = new WalletId(storeId, "BTC").ToString();
                var note = new JObject { ["comment"] = Comment }.ToString();
                await using var db = dbFactory.CreateContext();
                await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
                if (await RemovePending(db, storeId, sweep.AttemptId) == 1)
                {
                    // Write the same metadata as the wallet UI, atomically and only when no comment exists.
                    await db.Database.ExecuteSqlInterpolatedAsync($"""
                        INSERT INTO "WalletObjects" ("WalletId", "Type", "Id", "Data")
                        VALUES ({walletId}, {WalletObjectData.Types.Tx}, {receipt.TransactionId.ToString()}, {note}::jsonb)
                        ON CONFLICT ("WalletId", "Type", "Id")
                        DO UPDATE SET "Data" = COALESCE("WalletObjects"."Data", jsonb_build_object()) || EXCLUDED."Data"
                        WHERE NULLIF("WalletObjects"."Data" ->> 'comment', '') IS NULL
                        """, cancellationToken);
                }
                await transaction.CommitAsync(cancellationToken);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Could not reconcile the BreezSpark treasury sweep for store {StoreId}", storeId);
            }
        }
    }
}

internal sealed record StoreWalletDestination(string Address, string Derivation);
internal sealed record PendingStoreWalletSweep(
    StoreWalletDestination Destination, long AmountSats, string AttemptId, DateTimeOffset SubmittedAt);

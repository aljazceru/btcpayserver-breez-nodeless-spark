using BTCPayServer.Controllers;
using BTCPayServer.Plugins;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace BTCPayServer.Plugins.BreezSpark;

internal sealed class BreezSparkPluginResourcesFilter : IResultFilter
{
    private const string RepositoryUrl = "https://github.com/aljazceru/btcpayserver-breez-nodeless-spark";
    private static readonly string PluginIdentifier = typeof(BreezSparkPlugin).Assembly.GetName().Name!;

    public void OnResultExecuting(ResultExecutingContext context)
    {
        if (context.Result is not ViewResult { Model: UIServerController.ListPluginsViewModel model })
            return;

        // Manually uploaded plugins do not necessarily have a matching catalog entry.
        if (!model.DownloadedPluginsByIdentifier.TryGetValue(PluginIdentifier, out var resources))
        {
            resources = new PluginService.AvailablePlugin { Identifier = PluginIdentifier };
            model.DownloadedPluginsByIdentifier.Add(PluginIdentifier, resources);
        }

        resources.Source ??= RepositoryUrl;
        if (string.IsNullOrEmpty(resources.Documentation))
            resources.Documentation = RepositoryUrl + "#readme";
    }

    public void OnResultExecuted(ResultExecutedContext context)
    {
    }
}

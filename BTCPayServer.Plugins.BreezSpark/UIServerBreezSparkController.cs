using System.Threading.Tasks;
using BTCPayServer.Abstractions.Constants;
using BTCPayServer.Client;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BTCPayServer.Plugins.BreezSpark;

[Authorize(Policy = Policies.CanModifyServerSettings, AuthenticationSchemes = AuthenticationSchemes.Cookie)]
[AutoValidateAntiforgeryToken]
[Route("server/breezspark")]
public class UIServerBreezSparkController(BreezSparkService breezService) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Configure() => View(await breezService.HasStoredApiKey());

    [HttpPost]
    public async Task<IActionResult> Configure([FromForm] string command, [FromForm] string? apiKey)
    {
        switch (command)
        {
            case "save" when string.IsNullOrWhiteSpace(apiKey):
                ModelState.AddModelError(string.Empty, "Enter a Breez API key.");
                return await Configure();
            case "save":
                await breezService.SetStoredApiKey(apiKey!.Trim());
                TempData[WellKnownTempData.SuccessMessage] = "Default Breez API key saved.";
                break;
            case "remove":
                await breezService.SetStoredApiKey(null);
                TempData[WellKnownTempData.SuccessMessage] = "Stored default Breez API key removed.";
                break;
            default:
                return BadRequest();
        }

        return RedirectToAction(nameof(Configure));
    }
}

using CivicVoice.Application.Interfaces;
using CivicVoice.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace CivicVoice.Web.Controllers;

/// <summary>
/// Dedicated controller demonstrating ASP.NET Core Remote Validation.
/// Validates dynamic form values asynchronously from the browser via AJAX.
/// </summary>
public class ValidationController : Controller
{
    private readonly IWardService _wardService;
    private readonly CivicVoiceApiClient _apiClient;
    private readonly bool _serviceApisEnabled;

    public ValidationController(
        IWardService wardService,
        CivicVoiceApiClient apiClient,
        IConfiguration configuration)
    {
        _wardService = wardService;
        _apiClient = apiClient;
        _serviceApisEnabled = configuration.GetValue<bool>("ServiceApiIntegration:Enabled");
    }

    [HttpGet]
    [HttpPost]
    public async Task<IActionResult> ValidateWard(int wardId, CancellationToken ct)
    {
        if (wardId <= 0)
        {
            return Json("Please select a valid municipal ward.");
        }

        var exists = _serviceApisEnabled
            ? (await _apiClient.GetWardsAsync(ct)).Any(ward => ward.Id == wardId)
            : await _wardService.WardExistsAsync(wardId, ct);
        if (!exists)
        {
            return Json($"Municipal Ward #{wardId} was not found in city records.");
        }

        return Json(true);
    }
}

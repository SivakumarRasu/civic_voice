using System.Security.Claims;
using CivicVoice.Application.Interfaces;
using CivicVoice.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CivicVoice.Web.Controllers;

[Authorize(Roles = "Citizen")]
public class FeedbackController : Controller
{
    private readonly IFeedbackService _feedbackService;
    private readonly CivicVoiceApiClient _apiClient;
    private readonly ILogger<FeedbackController> _logger;
    private readonly bool _serviceApisEnabled;

    public FeedbackController(
        IFeedbackService feedbackService,
        CivicVoiceApiClient apiClient,
        IConfiguration configuration,
        ILogger<FeedbackController> logger)
    {
        _feedbackService = feedbackService;
        _apiClient = apiClient;
        _logger = logger;
        _serviceApisEnabled = configuration.GetValue<bool>("ServiceApiIntegration:Enabled");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit(int grievanceId, int rating, string? comments, CancellationToken ct)
    {
        var citizenId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.Identity?.Name;
        if (string.IsNullOrEmpty(citizenId))
        {
            return Unauthorized();
        }

        if (_serviceApisEnabled)
        {
            try
            {
                await _apiClient.SubmitFeedbackAsync(grievanceId, rating, comments, ct);
                TempData["SuccessMessage"] = "Thank you! Your feedback has been submitted successfully.";
            }
            catch (HttpRequestException exception)
            {
                _logger.LogWarning(exception, "Grievance API could not process feedback for grievance {GrievanceId}.", grievanceId);
                TempData["ErrorMessage"] = "Feedback could not be submitted. Please review the grievance and try again.";
            }

            return RedirectToAction("Details", "Grievances", new { id = grievanceId });
        }

        var result = await _feedbackService.SubmitFeedbackAsync(grievanceId, citizenId, rating, comments, ct);
        if (!result.Success)
        {
            TempData["ErrorMessage"] = result.ErrorMessage;
        }
        else
        {
            TempData["SuccessMessage"] = "Thank you! Your feedback has been submitted successfully.";
        }

        return RedirectToAction("Details", "Grievances", new { id = grievanceId });
    }
}

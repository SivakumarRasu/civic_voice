using System.ComponentModel.DataAnnotations;
using CivicVoice.Domain.Entities;
using CivicVoice.Domain.Enums;
using CivicVoice.Web.Services;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CivicVoice.Web.ViewModels;

public class LoginViewModel
{
    [Required(ErrorMessage = "Email or Username is required.")]
    [Display(Name = "Email or Username")]
    public string EmailOrUsername { get; set; } = string.Empty;

    [Required(ErrorMessage = "Password is required.")]
    [DataType(DataType.Password)]
    [Display(Name = "Password")]
    public string Password { get; set; } = string.Empty;

    [Display(Name = "Remember Me")]
    public bool RememberMe { get; set; }

    public string? ReturnUrl { get; set; }
}

public class RegisterViewModel
{
    [Required]
    [EmailAddress]
    [Display(Name = "Official Email")]
    public string Email { get; set; } = string.Empty;

    [Required]
    [StringLength(100, MinimumLength = 3)]
    [Display(Name = "Full Name")]
    public string FullName { get; set; } = string.Empty;

    [Required]
    [StringLength(100, MinimumLength = 12, ErrorMessage = "Password must be at least 12 characters long.")]
    [DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;

    [DataType(DataType.Password)]
    [Display(Name = "Confirm Password")]
    [Compare("Password", ErrorMessage = "The password and confirmation password do not match.")]
    public string ConfirmPassword { get; set; } = string.Empty;

}

public sealed class AccountProfileViewModel
{
    [Required, StringLength(100, MinimumLength = 3)]
    [Display(Name = "Full name")]
    public string DisplayName { get; set; } = string.Empty;

    [EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Phone, StringLength(32)]
    [Display(Name = "Phone number")]
    public string PhoneNumber { get; set; } = string.Empty;

    public string Role { get; set; } = string.Empty;
}

public sealed class ChangePasswordViewModel
{
    [Required, DataType(DataType.Password)]
    public string CurrentPassword { get; set; } = string.Empty;

    [Required, StringLength(100, MinimumLength = 12)]
    [DataType(DataType.Password)]
    public string NewPassword { get; set; } = string.Empty;

    [Required, DataType(DataType.Password)]
    [Compare(nameof(NewPassword))]
    public string ConfirmPassword { get; set; } = string.Empty;
}

public sealed class CitizenDashboardViewModel
{
    public string DisplayName { get; set; } = string.Empty;
    public int TotalGrievances { get; set; }
    public int PendingGrievances { get; set; }
    public int InProgressGrievances { get; set; }
    public int ResolvedGrievances { get; set; }
    public IReadOnlyList<Grievance> RecentGrievances { get; set; } = [];
}

public sealed class SlaAnalyticsViewModel
{
    public int TotalTracked { get; set; }
    public int ActiveCases { get; set; }
    public int ApproachingDeadline { get; set; }
    public int BreachedCases { get; set; }
    public int ResolvedCases { get; set; }
    public int ResolvedOnTime { get; set; }
    public double? CompliancePercentage { get; set; }
    public double? AverageResolutionHours { get; set; }
    public IReadOnlyList<ApiSlaDepartmentMetric> Departments { get; set; } = [];
    public IReadOnlyList<ApiSlaTrendPoint> Trends { get; set; } = [];
    public IReadOnlyList<ApiSlaEscalation> RecentEscalations { get; set; } = [];
    public IReadOnlyList<ApiSlaBreach> Breaches { get; set; } = [];
    public DateTime? FromUtc { get; set; }
    public DateTime? ToUtc { get; set; }
    public int? DepartmentId { get; set; }
    public int? CategoryId { get; set; }
    public GrievanceStatus? Status { get; set; }
    public List<SelectListItem> DepartmentsOptions { get; set; } = [];
    public List<SelectListItem> CategoriesOptions { get; set; } = [];
    public string? DataUnavailableMessage { get; set; }
}

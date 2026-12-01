using System.Security.Claims;
using CivicVoice.Application.Interfaces;
using CivicVoice.Domain.Entities;
using CivicVoice.Domain.Enums;
using CivicVoice.Web.Controllers;
using CivicVoice.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace CivicVoice.Tests;

public class GrievancesControllerAuthorizationTests
{
    [Fact]
    public async Task Details_HidesAnotherCitizensGrievance()
    {
        var grievanceService = new Mock<IGrievanceService>();
        grievanceService.Setup(service => service.GetGrievanceByIdAsync(42, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Grievance { GrievanceId = 42, CitizenId = "owner-1" });
        var feedbackService = new Mock<IFeedbackService>();
        var controller = CreateController(grievanceService.Object, feedbackService.Object);
        SetPrincipal(controller, "citizen-2", "Citizen");

        var result = await controller.Details(42, CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
        feedbackService.Verify(
            service => service.GetFeedbacksForGrievanceAsync(42, It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task UpdateStatus_ForbidsOfficerNotAssignedToGrievance()
    {
        var assignmentRepository = new Mock<IAssignmentRepository>();
        assignmentRepository.Setup(repository => repository.IsAssignedToOfficerAsync(
                42, "officer-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        var grievanceService = new Mock<IGrievanceService>();
        var controller = CreateController(grievanceService.Object, Mock.Of<IFeedbackService>(),
            assignmentRepository.Object);
        SetPrincipal(controller, "officer-1", "DepartmentOfficer");

        var result = await controller.UpdateStatus(
            42, GrievanceStatus.InProgress, CancellationToken.None);

        Assert.IsType<ForbidResult>(result);
        grievanceService.Verify(
            service => service.UpdateStatusAsync(
                It.IsAny<int>(), It.IsAny<GrievanceStatus>(), It.IsAny<string>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    private static GrievancesController CreateController(
        IGrievanceService grievanceService,
        IFeedbackService feedbackService,
        IAssignmentRepository? assignmentRepository = null)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["ServiceApiIntegration:Enabled"] = "false" }).Build();

        return new GrievancesController(
            grievanceService,
            Mock.Of<ICategoryService>(),
            Mock.Of<IWardService>(),
            Mock.Of<IDepartmentService>(),
            feedbackService,
            assignmentRepository ?? Mock.Of<IAssignmentRepository>(),
            Mock.Of<IWebHostEnvironment>(),
            NullLogger<GrievancesController>.Instance,
            new CivicVoiceApiClient(new HttpClient()),
            configuration);
    }

    private static void SetPrincipal(Controller controller, string userId, string role)
    {
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                [
                    new Claim(ClaimTypes.NameIdentifier, userId),
                    new Claim(ClaimTypes.Role, role)
                ], "test"))
            }
        };
    }
}

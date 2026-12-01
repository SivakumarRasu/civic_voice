using System.Security.Claims;
using System.Net;
using System.Text;
using System.Text.Json;
using CivicVoice.Application.DTOs;
using CivicVoice.Application.Interfaces;
using CivicVoice.Domain.Entities;
using CivicVoice.Domain.Enums;
using CivicVoice.Web.Controllers;
using CivicVoice.Web.Services;
using CivicVoice.Web.ViewModels;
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

    [Fact]
    public async Task Index_ForbidsOfficerRequestingUnassignedDepartment()
    {
        var assignmentRepository = new Mock<IAssignmentRepository>();
        assignmentRepository.Setup(repository => repository.GetByOfficerIdAsync(
                "officer-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync([new Assignment { DepartmentId = 7 }]);
        var grievanceService = new Mock<IGrievanceService>();
        var controller = CreateController(
            grievanceService.Object,
            Mock.Of<IFeedbackService>(),
            assignmentRepository.Object);
        SetPrincipal(controller, "officer-1", "DepartmentOfficer");

        var result = await controller.Index(
            searchTerm: null,
            status: null,
            wardId: null,
            departmentId: 8,
            overdueOnly: false,
            categoryId: null,
            fromDate: null,
            toDate: null,
            slaStatus: null,
            sortBy: null,
            sortDescending: null,
            page: null,
            pageSize: null,
            ct: CancellationToken.None);

        Assert.IsType<ForbidResult>(result);
        grievanceService.Verify(
            service => service.SearchGrievancesAsync(
                It.IsAny<GrievanceSearchDto>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Details_WithServiceIntegrationRendersTheFullGrievanceView()
    {
        var attachment = new ApiAttachment(
            1, "evidence.jpg", "image/jpeg", 2048, "complaints/evidence.jpg", DateTime.UtcNow);
        var apiGrievance = new ApiGrievance(
            42, "citizen-1", 3, 5, 9, "Pothole on the road", false, (int)GrievanceStatus.Submitted,
            DateTime.UtcNow, DateTime.UtcNow.AddHours(24), "version", [attachment]);
        var handler = new StubHttpMessageHandler(request => request.RequestUri!.AbsolutePath switch
        {
            "/api/v1/grievances/42" => JsonResponse(apiGrievance),
            "/api/v1/wards" => JsonResponse<IReadOnlyList<ApiWard>>(
                [new ApiWard(3, "Ward 3", "South", "500003")]),
            "/api/v1/categories" => JsonResponse<IReadOnlyList<ApiCategory>>(
                [new ApiCategory(5, "Road Damage", null, 48, 9)]),
            "/api/v1/departments" => JsonResponse<IReadOnlyList<ApiDepartment>>(
                [new ApiDepartment(9, "Roads Department", "roads@example.test", true)]),
            "/api/v1/grievances/42/feedback" => JsonResponse<IReadOnlyList<ApiFeedback>>([]),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound)
        });
        var controller = CreateController(
            Mock.Of<IGrievanceService>(),
            Mock.Of<IFeedbackService>(),
            serviceApisEnabled: true,
            apiHttpClient: new HttpClient(handler) { BaseAddress = new Uri("http://localhost/") });
        SetPrincipal(controller, "citizen-1", "Citizen");

        var result = await controller.Details(42, CancellationToken.None);

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<GrievanceDetailsViewModel>(view.Model);
        Assert.Equal(42, model.Grievance.GrievanceId);
        Assert.Equal("Ward 3", model.Grievance.Ward.Name);
        Assert.Equal("Road Damage", model.Grievance.Category.Name);
        Assert.Equal("evidence.jpg", Assert.Single(model.Attachments).FileName);
    }

    private static GrievancesController CreateController(
        IGrievanceService grievanceService,
        IFeedbackService feedbackService,
        IAssignmentRepository? assignmentRepository = null,
        bool serviceApisEnabled = false,
        HttpClient? apiHttpClient = null)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["ServiceApiIntegration:Enabled"] = serviceApisEnabled.ToString()
            }).Build();

        return new GrievancesController(
            grievanceService,
            Mock.Of<ICategoryService>(),
            Mock.Of<IWardService>(),
            Mock.Of<IDepartmentService>(),
            feedbackService,
            assignmentRepository ?? Mock.Of<IAssignmentRepository>(),
            Mock.Of<IWebHostEnvironment>(),
            NullLogger<GrievancesController>.Instance,
            new CivicVoiceApiClient(apiHttpClient ?? new HttpClient()),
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

    private static HttpResponseMessage JsonResponse<T>(T value) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(
                JsonSerializer.Serialize(value, new JsonSerializerOptions(JsonSerializerDefaults.Web)),
                Encoding.UTF8,
                "application/json")
        };

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, HttpResponseMessage> responseFactory) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responseFactory(request));
    }
}

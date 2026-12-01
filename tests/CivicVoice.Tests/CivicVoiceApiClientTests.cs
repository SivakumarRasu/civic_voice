using System.Net;
using System.Text;
using System.Text.Json;
using CivicVoice.Domain.Enums;
using CivicVoice.Web.Services;

namespace CivicVoice.Tests;

public class CivicVoiceApiClientTests
{
    [Fact]
    public async Task GetMyGrievancesAsync_FetchesEveryPageAndPassesFilters()
    {
        var requests = new List<string>();
        var handler = new StubHttpMessageHandler(request =>
        {
            requests.Add(request.RequestUri!.PathAndQuery);
            var page = int.Parse(request.RequestUri.Query
                .Split('&')
                .Single(part => part.StartsWith("?page=", StringComparison.Ordinal) ||
                                part.StartsWith("page=", StringComparison.Ordinal))
                .Split('=')[1]);
            var response = new ApiPagedResponse<ApiGrievance>(
                [CreateGrievance(page)],
                page,
                100,
                2,
                2);
            return JsonResponse(response);
        });
        var client = CreateClient(handler);

        var grievances = await client.GetMyGrievancesAsync(
            new ApiGrievanceSearch("pothole repair", GrievanceStatus.InProgress, 7), CancellationToken.None);

        Assert.Equal([1, 2], grievances.Select(grievance => grievance.Id));
        Assert.Equal(2, requests.Count);
        Assert.Contains("search=pothole%20repair", requests[0]);
        Assert.Contains("status=2", requests[0]);
        Assert.Contains("wardId=7", requests[0]);
        Assert.StartsWith("/api/v1/grievances/my?", requests[0]);
        Assert.Contains("page=2", requests[1]);
    }

    [Fact]
    public void ApiGrievanceMapper_MapsServiceRecordAndCatalogLabels()
    {
        var grievance = CreateGrievance(42);
        var mapped = Assert.Single(ApiGrievanceMapper.ToDomain(
            [grievance],
            [new ApiWard(3, "Ward 3", "South", "500003")],
            [new ApiCategory(5, "Road Damage", null, 48, 9)],
            [new ApiDepartment(9, "Roads Department", "roads@example.test", true)]));

        Assert.Equal(42, mapped.GrievanceId);
        Assert.Equal(GrievanceStatus.InProgress, mapped.Status);
        Assert.Equal("Ward 3", mapped.Ward.Name);
        Assert.Equal("Road Damage", mapped.Category.Name);
        Assert.Equal("Roads Department", mapped.Category.Department.Name);
    }

    private static ApiGrievance CreateGrievance(int id) =>
        new(id, "citizen-1", 3, 5, 9, "Pothole on the road", false, (int)GrievanceStatus.InProgress,
            DateTime.UtcNow, DateTime.UtcNow.AddHours(24), "version", []);

    private static CivicVoiceApiClient CreateClient(HttpMessageHandler handler) =>
        new(new HttpClient(handler) { BaseAddress = new Uri("http://localhost/") });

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

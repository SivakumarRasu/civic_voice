using CivicVoice.Domain.Entities;
using CivicVoice.Domain.Enums;

namespace CivicVoice.Web.Services;

public static class ApiGrievanceMapper
{
    public static IReadOnlyList<Grievance> ToDomain(
        IEnumerable<ApiGrievance> grievances,
        IReadOnlyCollection<ApiWard> wards,
        IReadOnlyCollection<ApiCategory> categories,
        IReadOnlyCollection<ApiDepartment> departments) =>
        Map(
            grievances.Select(grievance => new ApiGrievanceData(
                grievance.Id,
                grievance.CitizenId,
                grievance.WardId,
                grievance.CategoryId,
                grievance.DepartmentId,
                grievance.Description,
                grievance.IsAnonymous,
                grievance.Status,
                grievance.CreatedAtUtc,
                grievance.DueAtUtc)),
            wards,
            categories,
            departments);

    public static IReadOnlyList<Grievance> ToDomain(
        IEnumerable<ApiPublicGrievance> grievances,
        IReadOnlyCollection<ApiWard> wards,
        IReadOnlyCollection<ApiCategory> categories,
        IReadOnlyCollection<ApiDepartment> departments) =>
        Map(
            grievances.Select(grievance => new ApiGrievanceData(
                grievance.Id,
                string.Empty,
                grievance.WardId,
                grievance.CategoryId,
                grievance.DepartmentId,
                grievance.Description,
                grievance.IsAnonymous,
                grievance.Status,
                grievance.CreatedAtUtc,
                grievance.DueAtUtc)),
            wards,
            categories,
            departments);

    private static IReadOnlyList<Grievance> Map(
        IEnumerable<ApiGrievanceData> grievances,
        IReadOnlyCollection<ApiWard> wards,
        IReadOnlyCollection<ApiCategory> categories,
        IReadOnlyCollection<ApiDepartment> departments)
    {
        var wardsById = wards.ToDictionary(x => x.Id);
        var categoriesById = categories.ToDictionary(x => x.Id);
        var departmentsById = departments.ToDictionary(x => x.Id);

        return grievances.Select(grievance =>
        {
            if (!Enum.IsDefined(typeof(GrievanceStatus), grievance.Status))
            {
                throw new InvalidDataException($"The grievance API returned unknown status {grievance.Status}.");
            }

            var category = categoriesById.TryGetValue(grievance.CategoryId, out var apiCategory)
                ? new Category
                {
                    CategoryId = apiCategory.Id,
                    Name = apiCategory.Name,
                    DefaultSlaHours = apiCategory.SlaHours,
                    DepartmentId = grievance.DepartmentId,
                    Department = departmentsById.TryGetValue(grievance.DepartmentId, out var apiDepartment)
                        ? new Department
                        {
                            DepartmentId = apiDepartment.Id,
                            Name = apiDepartment.Name,
                            Email = apiDepartment.Email
                        }
                        : null!
                }
                : null;

            return new Grievance
            {
                GrievanceId = grievance.Id,
                CitizenId = grievance.CitizenId,
                WardId = grievance.WardId,
                CategoryId = grievance.CategoryId,
                Description = grievance.Description,
                IsAnonymous = grievance.IsAnonymous,
                CreatedAt = grievance.CreatedAtUtc,
                DueAt = grievance.DueAtUtc,
                Status = (GrievanceStatus)grievance.Status,
                Ward = wardsById.TryGetValue(grievance.WardId, out var apiWard)
                    ? new Ward
                    {
                        WardId = apiWard.Id,
                        Name = apiWard.Name,
                        Area = apiWard.Area,
                        Pincode = apiWard.Pincode
                    }
                    : null!,
                Category = category!
            };
        }).ToList();
    }

    private sealed record ApiGrievanceData(
        int Id,
        string CitizenId,
        int WardId,
        int CategoryId,
        int DepartmentId,
        string Description,
        bool IsAnonymous,
        int Status,
        DateTime CreatedAtUtc,
        DateTime DueAtUtc);
}

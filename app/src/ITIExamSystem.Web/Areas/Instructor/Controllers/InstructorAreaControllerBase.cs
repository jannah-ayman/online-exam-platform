using ITIExamSystem.Core.Entities;
using ITIExamSystem.Infrastructure.Repositories;
using ITIExamSystem.Web.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ITIExamSystem.Web.Areas.Instructor.Controllers;

[Area(AppRoles.Instructor)]
[Authorize(Policy = AppRoles.Instructor)]
public abstract class InstructorAreaControllerBase(AcademicRepository academicRepo) : AppControllerBase
{
    protected AcademicRepository AcademicRepo { get; } = academicRepo;

    protected Task<IReadOnlyList<InstructorCourseDto>> GetMyAssignmentsAsync() =>
        AcademicRepo.GetInstructorCoursesAsync(instructorId: CurrentUserId);

    protected async Task<IReadOnlyList<CourseDto>> GetMyAssignedCoursesAsync()
    {
        var assignments = await GetMyAssignmentsAsync();
        var courseIds = assignments.Select(a => a.CourseID).ToHashSet();
        if (courseIds.Count == 0)
            return [];

        var allCourses = await AcademicRepo.GetCoursesAsync();
        return allCourses.Where(c => courseIds.Contains(c.CourseID)).ToList();
    }

    protected async Task<bool> IsAssignedToCourseAsync(int courseId)
    {
        var assignments = await GetMyAssignmentsAsync();
        if (assignments.Any(a => a.CourseID == courseId))
            return true;

        TempData["Error"] = "You are not assigned to teach this course.";
        return false;
    }

    /// <summary>Students currently in the branch/track cohorts this instructor teaches the course to.</summary>
    protected async Task<HashSet<int>> GetMyStudentIdsAsync(int courseId)
    {
        var cohorts = (await GetMyAssignmentsAsync()).Where(a => a.CourseID == courseId);
        var students = await Task.WhenAll(cohorts.Select(a =>
            AcademicRepo.GetStudentsAsync(branchId: a.BranchID, trackId: a.TrackID)));
        return students.SelectMany(s => s).Select(s => s.StudentID).ToHashSet();
    }

    protected async Task<bool> IsAssignedToCohortAsync(int courseId, int branchId, int trackId)
    {
        var assignments = await GetMyAssignmentsAsync();
        if (assignments.Any(a => a.CourseID == courseId && a.BranchID == branchId && a.TrackID == trackId))
            return true;

        TempData["Error"] = "You are not assigned to teach this course for the selected branch and track cohort.";
        return false;
    }
}

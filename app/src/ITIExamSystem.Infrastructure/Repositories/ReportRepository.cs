using System.Data;
using System.Globalization;
using Dapper;
using ITIExamSystem.Core.Entities;
using ITIExamSystem.Infrastructure.Data;

namespace ITIExamSystem.Infrastructure.Repositories;

public sealed class ReportRepository(SqlConnectionFactory db)
{
    // 1. [Report].[SP_GetStudentByDepartment]
    public Task<IReadOnlyList<ReportStudentByDeptDto>> GetStudentsByDepartmentAsync(int trackId) =>
        db.QueryProcAsync<ReportStudentByDeptDto>("[Report].[SP_GetStudentByDepartment]", new { DepartmentID = trackId });

    // 2. [Report].[SP_GetStudentAllcoursesGrade]
    public Task<IReadOnlyList<ReportStudentCourseGradeDto>> GetStudentAllCoursesGradeAsync(int studentId) =>
        db.QueryProcAsync<ReportStudentCourseGradeDto>("[Report].[SP_GetStudentAllcoursesGrade]", new { id = studentId });

    // 3. [Report].[SP_GetInstructorCourses] (defensive column read for 'Number of Students')
    public async Task<IReadOnlyList<ReportInstructorCourseDto>> GetInstructorCoursesReportAsync(int instructorId)
    {
        await using var conn = db.CreateConnection();
        var rawRows = await conn.QueryAsync(
            "[Report].[SP_GetInstructorCourses]",
            new { InstructorID = instructorId },
            commandType: CommandType.StoredProcedure);

        var list = new List<ReportInstructorCourseDto>();
        foreach (IDictionary<string, object?> row in rawRows)
        {
            int courseId = row.TryGetValue("CourseID", out var cid) && cid is not null and not DBNull
                ? Convert.ToInt32(cid, CultureInfo.InvariantCulture)
                : 0;
            string name = row.TryGetValue("Name", out var nm) && nm is not null and not DBNull
                ? Convert.ToString(nm, CultureInfo.InvariantCulture) ?? ""
                : "";
            int studentCount = row.TryGetValue("Number of Students", out var cnt) && cnt is not null and not DBNull
                ? Convert.ToInt32(cnt, CultureInfo.InvariantCulture)
                : 0;

            list.Add(new ReportInstructorCourseDto
            {
                CourseID = courseId,
                Name = name,
                NumberOfStudents = studentCount
            });
        }
        return list;
    }

    // 4. [Report].[SP_GetTopicsByCourseId]
    public Task<IReadOnlyList<ReportTopicByCourseDto>> GetTopicsByCourseIdAsync(int courseId) =>
        db.QueryProcAsync<ReportTopicByCourseDto>("[Report].[SP_GetTopicsByCourseId]", new { id = courseId });

    // 5. [Report].[SP_GetExamQuestions] (Omits IsCorrect — safe for student exam paper & printable exam sheet)
    public Task<IReadOnlyList<ReportExamQuestionRowDto>> GetExamQuestionsPaperAsync(int examId) =>
        db.QueryProcAsync<ReportExamQuestionRowDto>("[Report].[SP_GetExamQuestions]", new { ExamID = examId });
}

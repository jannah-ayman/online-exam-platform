using ITIExamSystem.Core.Entities;
using ITIExamSystem.Infrastructure.Data;

namespace ITIExamSystem.Infrastructure.Repositories;

public sealed class AcademicRepository(SqlConnectionFactory db)
{
    // ==================== 1. BRANCH ====================
    public Task<IReadOnlyList<BranchDto>> GetBranchesAsync() =>
        db.QueryProcAsync<BranchDto>("[CRUD].[SP_Branch_Select]");

    public Task CreateBranchAsync(string name, string location) =>
        db.ExecuteProcAsync("[CRUD].[SP_Branch_Insert]", new { Name = name, Location = location });

    public Task UpdateBranchAsync(int branchId, string? name, string? location) =>
        db.ExecuteProcAsync("[CRUD].[SP_Branch_Update]", new { BranchID = branchId, Name = name, Location = location });

    public Task DeleteBranchAsync(int branchId) =>
        db.ExecuteProcAsync("[CRUD].[SP_Branch_Delete]", new { BranchID = branchId });

    // ==================== 2. TRACK ====================
    public Task<IReadOnlyList<TrackDto>> GetTracksAsync() =>
        db.QueryProcAsync<TrackDto>("[CRUD].[SP_Track_Select]");

    public Task CreateTrackAsync(string trackName, string? description) =>
        db.ExecuteProcAsync("[CRUD].[SP_Track_Insert]", new { TrackName = trackName, TrackDescription = description });

    public Task UpdateTrackAsync(int trackId, string? trackName, string? description) =>
        db.ExecuteProcAsync("[CRUD].[SP_Track_Update]", new { TrackID = trackId, TrackName = trackName, TrackDescription = description });

    public Task DeleteTrackAsync(int trackId) =>
        db.ExecuteProcAsync("[CRUD].[SP_Track_Delete]", new { TrackID = trackId });

    // ==================== 3. BRANCH_TRACK ====================
    public Task<IReadOnlyList<BranchTrackDto>> GetBranchTracksAsync(int? branchId = null, int? trackId = null) =>
        db.QueryProcAsync<BranchTrackDto>("[CRUD].[SP_BranchTrack_Select]", new { BranchID = branchId, TrackID = trackId });

    public Task LinkBranchTrackAsync(int branchId, int trackId) =>
        db.ExecuteProcAsync("[CRUD].[SP_BranchTrack_Insert]", new { BranchID = branchId, TrackID = trackId });

    public Task UpdateBranchTrackAsync(int oldBranchId, int oldTrackId, int newBranchId, int newTrackId) =>
        db.ExecuteProcAsync(
            "[CRUD].[SP_BranchTrack_Update]",
            new { OldBranchID = oldBranchId, OldTrackID = oldTrackId, NewBranchID = newBranchId, NewTrackID = newTrackId });

    public Task UnlinkBranchTrackAsync(int branchId, int trackId) =>
        db.ExecuteProcAsync("[CRUD].[SP_BranchTrack_Delete]", new { BranchID = branchId, TrackID = trackId });

    // ==================== 4. COURSE ====================
    public Task<IReadOnlyList<CourseDto>> GetCoursesAsync() =>
        db.QueryProcAsync<CourseDto>("[CRUD].[SP_Course_Select]");

    public Task CreateCourseAsync(string name, int points, int hours) =>
        db.ExecuteProcAsync("[CRUD].[SP_Course_Insert]", new { Name = name, Points = points, Hours = hours });

    public Task UpdateCourseAsync(int courseId, string? name, int? points, int? hours) =>
        db.ExecuteProcAsync("[CRUD].[SP_Course_Update]", new { CourseID = courseId, Name = name, Points = points, Hours = hours });

    public Task DeleteCourseAsync(int courseId) =>
        db.ExecuteProcAsync("[CRUD].[SP_Course_Delete]", new { CourseID = courseId });

    // ==================== 5. TOPIC ====================
    public Task<IReadOnlyList<TopicDto>> GetTopicsAsync(int? topicId = null, int? courseId = null) =>
        db.QueryProcAsync<TopicDto>("[CRUD].[SP_Topic_Select]", new { TopicID = topicId, CourseID = courseId });

    public Task CreateTopicAsync(string name, int courseId) =>
        db.ExecuteProcAsync("[CRUD].[SP_Topic_Insert]", new { Name = name, CourseID = courseId });

    public Task UpdateTopicAsync(int topicId, string? name, int? courseId) =>
        db.ExecuteProcAsync("[CRUD].[SP_Topic_Update]", new { TopicID = topicId, Name = name, CourseID = courseId });

    public Task DeleteTopicAsync(int topicId) =>
        db.ExecuteProcAsync("[CRUD].[SP_Topic_Delete]", new { TopicID = topicId });

    // ==================== 6. COURSE_TRACK ====================
    public Task<IReadOnlyList<CourseTrackDto>> GetCourseTracksAsync(int? courseId = null, int? trackId = null) =>
        db.QueryProcAsync<CourseTrackDto>("[CRUD].[SP_CourseTrack_Select]", new { CourseID = courseId, TrackID = trackId });

    public Task LinkCourseTrackAsync(int courseId, int trackId) =>
        db.ExecuteProcAsync("[CRUD].[SP_CourseTrack_Insert]", new { CourseID = courseId, TrackID = trackId });

    public Task UpdateCourseTrackAsync(int oldCourseId, int oldTrackId, int newCourseId, int newTrackId) =>
        db.ExecuteProcAsync(
            "[CRUD].[SP_CourseTrack_Update]",
            new { OldCourseID = oldCourseId, OldTrackID = oldTrackId, NewCourseID = newCourseId, NewTrackID = newTrackId });

    public Task UnlinkCourseTrackAsync(int courseId, int trackId) =>
        db.ExecuteProcAsync("[CRUD].[SP_CourseTrack_Delete]", new { CourseID = courseId, TrackID = trackId });

    // ==================== 7. INSTRUCTOR ====================
    public Task<IReadOnlyList<InstructorDto>> GetInstructorsAsync(int? instructorId = null, int? branchId = null, int? trackId = null) =>
        db.QueryProcAsync<InstructorDto>(
            "[CRUD].[SP_Instructor_Select]",
            new { InstructorID = instructorId, BranchID = branchId, TrackID = trackId });

    public Task CreateInstructorAsync(string firstName, string lastName, string email, string passwordHash, string phone, int branchId, int trackId, string? gender) =>
        db.ExecuteProcAsync(
            "[CRUD].[SP_Instructor_Insert]",
            new
            {
                FirstName = firstName,
                LastName = lastName,
                Email = email,
                PasswordHash = passwordHash,
                Phone = phone,
                BranchID = branchId,
                TrackID = trackId,
                Gender = gender
            });

    public Task UpdateInstructorAsync(int instructorId, string? firstName, string? lastName, string? email, string? passwordHash, string? phone, int? branchId, int? trackId, string? gender) =>
        db.ExecuteProcAsync(
            "[CRUD].[SP_Instructor_Update]",
            new
            {
                InstructorID = instructorId,
                FirstName = firstName,
                LastName = lastName,
                Email = email,
                PasswordHash = string.IsNullOrWhiteSpace(passwordHash) ? null : passwordHash,
                Phone = phone,
                BranchID = branchId,
                TrackID = trackId,
                Gender = gender
            });

    public Task DeleteInstructorAsync(int instructorId) =>
        db.ExecuteProcAsync("[CRUD].[SP_Instructor_Delete]", new { InstructorID = instructorId });

    // ==================== 8. INSTRUCTOR_COURSE ====================
    public Task<IReadOnlyList<InstructorCourseDto>> GetInstructorCoursesAsync(int? branchId = null, int? trackId = null, int? instructorId = null) =>
        db.QueryProcAsync<InstructorCourseDto>(
            "[CRUD].[SP_InstructorCourse_Select]",
            new { BranchID = branchId, TrackID = trackId, InstructorID = instructorId });

    public Task AssignInstructorCourseAsync(int branchId, int courseId, int trackId, int instructorId) =>
        db.ExecuteProcAsync(
            "[CRUD].[SP_InstructorCourse_Insert]",
            new { BranchID = branchId, CourseID = courseId, TrackID = trackId, InstructorID = instructorId });

    public Task UpdateInstructorCourseAsync(int branchId, int courseId, int trackId, int? newInstructorId, int? newBranchId = null, int? newCourseId = null, int? newTrackId = null) =>
        db.ExecuteProcAsync(
            "[CRUD].[SP_InstructorCourse_Update]",
            new
            {
                BranchID = branchId,
                CourseID = courseId,
                TrackID = trackId,
                NewInstructorID = newInstructorId,
                NewBranchID = newBranchId,
                NewCourseID = newCourseId,
                NewTrackID = newTrackId
            });

    public Task DeleteInstructorCourseAsync(int branchId, int courseId, int trackId) =>
        db.ExecuteProcAsync("[CRUD].[SP_InstructorCourse_Delete]", new { BranchID = branchId, CourseID = courseId, TrackID = trackId });

    // ==================== 9. STUDENT ====================
    public Task<IReadOnlyList<StudentDto>> GetStudentsAsync(int? studentId = null, int? branchId = null, int? trackId = null, string? status = null) =>
        db.QueryProcAsync<StudentDto>(
            "[CRUD].[SP_Student_Select]",
            new { StudentID = studentId, BranchID = branchId, TrackID = trackId, Status = string.IsNullOrWhiteSpace(status) ? null : status });

    public Task CreateStudentAsync(string firstName, string lastName, string email, string passwordHash, string phone, string university, string faculty, decimal gpa, int branchId, int trackId, string? address, string? gender, string status) =>
        db.ExecuteProcAsync(
            "[CRUD].[SP_Student_Insert]",
            new
            {
                FirstName = firstName,
                LastName = lastName,
                Email = email,
                PasswordHash = passwordHash,
                Phone = phone,
                University = university,
                Faculty = faculty,
                GPA = gpa,
                BranchID = branchId,
                TrackID = trackId,
                Address = address,
                Gender = gender,
                Status = status
            });

    public Task UpdateStudentAsync(int studentId, string? firstName, string? lastName, string? email, string? passwordHash, string? phone, string? university, string? faculty, string? address, decimal? gpa, int? branchId, int? trackId, string? gender, string? status) =>
        db.ExecuteProcAsync(
            "[CRUD].[SP_Student_Update]",
            new
            {
                StudentID = studentId,
                FirstName = firstName,
                LastName = lastName,
                Email = email,
                PasswordHash = string.IsNullOrWhiteSpace(passwordHash) ? null : passwordHash,
                Phone = phone,
                University = university,
                Faculty = faculty,
                Address = address,
                GPA = gpa,
                BranchID = branchId,
                TrackID = trackId,
                Gender = gender,
                Status = status
            });

    public Task DeleteStudentAsync(int studentId) =>
        db.ExecuteProcAsync("[CRUD].[SP_Student_Delete]", new { StudentID = studentId });
}

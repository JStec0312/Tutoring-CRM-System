using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Tutoring.Api.Features.Lessons.GetCurrentLesson;
using Tutoring.Domain.Lessons;
using Tutoring.Domain.Students;
using Tutoring.IntegrationTests.Infrastructure;

namespace Tutoring.IntegrationTests.Features.Lessons.GetCurrentLesson;

[Collection(IntegrationTestCollection.Name)]
public sealed class GetCurrentLessonTests(IntegrationTestFixture fixture) : LessonIntegrationTestBase(fixture)
{
    protected override DateTimeOffset AgreementCreatedAtUtc { get; } = DateTimeOffset.UtcNow.AddDays(-30);

    [Fact]
    public async Task InProgressLesson_IsReturnedToItsTutorAndStudentOnly()
    {
        var tutor = await CreateTutorAsync("current-tutor@test.pl", "current-tutor");
        var student = await CreateStudentAsync("current-student@test.pl", "current-student");
        var outsider = await CreateStudentAsync("current-outsider@test.pl", "current-outsider");
        var agreement = await CreateAgreementAsync(tutor.Email, student.StudentId);
        var now = DateTimeOffset.UtcNow;
        await CreateLessonAsync(agreement, now.AddDays(1), now.AddDays(1).AddHours(1));
        var lessonId = await CreateLessonAsync(agreement, now.AddMinutes(-10), now.AddMinutes(50));
        await ExecuteDbAsync(async db =>
        {
            var lesson = await db.Lessons.SingleAsync(item => item.Id == new LessonId(lessonId));
            lesson.Start(now);
            await db.SaveChangesAsync();
        });

        Assert.Equal(lessonId, (await ReadAsync(true, tutor.AccessToken)).Lesson!.LessonId);
        var current = (await ReadAsync(false, student.AccessToken)).Lesson!;
        Assert.Equal(lessonId, current.LessonId);
        Assert.Equal("current-tutor", current.TutorUserName);
        Assert.True(current.StudentHasAccount);
        Assert.Null((await ReadAsync(false, outsider.AccessToken)).Lesson);
    }

    [Fact]
    public async Task ManualStudent_CurrentLessonHasNoStudentAccount()
    {
        var tutor = await CreateTutorAsync("manual-current@test.pl", "manual-current");
        var now = DateTimeOffset.UtcNow;
        var studentId = await ExecuteDbAsync(async db =>
        {
            var student = new Student(new StudentDisplayName("Manual student"), now);
            db.Students.Add(student);
            await db.SaveChangesAsync();
            return student.Id.Value;
        });
        var agreement = await CreateAgreementAsync(tutor.Email, studentId);
        var lessonId = await CreateLessonAsync(agreement, now.AddMinutes(-10), now.AddMinutes(50));
        await ExecuteDbAsync(async db =>
        {
            var lesson = await db.Lessons.SingleAsync(item => item.Id == new LessonId(lessonId));
            lesson.Start(now);
            await db.SaveChangesAsync();
        });

        var current = (await ReadAsync(true, tutor.AccessToken)).Lesson!;
        Assert.Equal(lessonId, current.LessonId);
        Assert.False(current.StudentHasAccount);
    }

    [Fact]
    public async Task ScheduledOrCompletedLessons_AreNotCurrent()
    {
        var tutor = await CreateTutorAsync("idle-tutor@test.pl", "idle-tutor");
        var student = await CreateStudentAsync("idle-student@test.pl", "idle-student");
        var agreement = await CreateAgreementAsync(tutor.Email, student.StudentId);
        var now = DateTimeOffset.UtcNow;
        await CreateLessonAsync(agreement, now.AddMinutes(-10), now.AddMinutes(50));
        var finished = await CreateLessonAsync(agreement, now.AddDays(-1), now.AddDays(-1).AddHours(1));
        await ExecuteDbAsync(async db =>
        {
            var lesson = await db.Lessons.SingleAsync(item => item.Id == new LessonId(finished));
            lesson.Complete(now);
            await db.SaveChangesAsync();
        });

        Assert.Null((await ReadAsync(true, tutor.AccessToken)).Lesson);
        Assert.Null((await ReadAsync(false, student.AccessToken)).Lesson);
    }

    [Fact]
    public async Task AuthenticationAndRequestedWorkspace_AreEnforced()
    {
        using var anonymous = await Client.GetAsync("/api/lessons/current");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        var tutor = await CreateTutorAsync("current-auth-tutor@test.pl", "current-auth-tutor");
        var student = await CreateStudentAsync("current-auth-student@test.pl", "current-auth-student");
        using var studentAsTutor = await GetAsync("/api/lessons/current?tutorOnly=true", student.AccessToken);
        using var tutorAsStudent = await GetAsync("/api/lessons/current", tutor.AccessToken);
        Assert.Equal(HttpStatusCode.Forbidden, studentAsTutor.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, tutorAsStudent.StatusCode);
    }

    private async Task<CurrentLessonResponse> ReadAsync(bool tutorOnly, string token)
    {
        using var response = await GetAsync($"/api/lessons/current?tutorOnly={tutorOnly}", token);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var json = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("tutorFirstName", json);
        Assert.DoesNotContain("tutorLastName", json);
        return (await response.Content.ReadFromJsonAsync<CurrentLessonResponse>())!;
    }

    private async Task<HttpResponseMessage> GetAsync(string url, string token)
    {
        using var request = CreateAuthorizedRequest(HttpMethod.Get, url, token);
        return await Client.SendAsync(request);
    }
}

using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Tutoring.Api.Features.Tutors.GetAssignedStudents;
using Tutoring.Domain.Billing;
using Tutoring.Domain.Students;
using Tutoring.Domain.TutoringAgreements;
using Tutoring.IntegrationTests.Infrastructure;

namespace Tutoring.IntegrationTests.Features.Tutors.GetAssignedStudents;

[Collection(IntegrationTestCollection.Name)]
public sealed class GetAssignedStudentsTests(
    IntegrationTestFixture fixture)
    : IntegrationTestBase(fixture)
{
    private const string Password = "Password123!";
    private const string Endpoint = "/api/tutors/me/students";

    [Fact]
    public async Task GetAssignedStudents_WithoutAccessToken_ShouldReturnUnauthorized()
    {
        var response = await Client.GetAsync(Endpoint);

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            response.StatusCode);
    }

    [Fact]
    public async Task GetAssignedStudents_AsStudent_ShouldReturnForbidden()
    {
        var student = await CreateStudentAsync(
            "student@test.pl",
            "student");

        var response = await Client.SendAsync(
            CreateAuthorizedRequest(
                HttpMethod.Get,
                Endpoint,
                student.AccessToken));

        Assert.Equal(
            HttpStatusCode.Forbidden,
            response.StatusCode);
    }

    [Fact]
    public async Task GetAssignedStudents_WithoutAssignments_ShouldReturnEmptyList()
    {
        var tutor = await CreateTutorAsync(
            "tutor@test.pl",
            "tutor");

        var response = await Client.SendAsync(
            CreateAuthorizedRequest(
                HttpMethod.Get,
                Endpoint,
                tutor.AccessToken));

        Assert.Equal(
            HttpStatusCode.OK,
            response.StatusCode);

        var students = await response.Content
            .ReadFromJsonAsync<List<AssignedStudentResponse>>();

        Assert.NotNull(students);
        Assert.Empty(students);
    }

    [Fact]
    public async Task GetAssignedStudents_ShouldMapAssignedStudentData()
    {
        var tutor = await CreateTutorAsync(
            "tutor@test.pl",
            "tutor");

        var student = await CreateStudentAsync(
            "student@test.pl",
            "student");

        var agreement = await CreateAgreementAsync(
            tutor.Email,
            student.Email);

        var response = await Client.SendAsync(
            CreateAuthorizedRequest(
                HttpMethod.Get,
                Endpoint,
                tutor.AccessToken));

        Assert.Equal(
            HttpStatusCode.OK,
            response.StatusCode);

        var students = await response.Content
            .ReadFromJsonAsync<List<AssignedStudentResponse>>();

        var result = Assert.Single(students!);

        Assert.Equal(student.StudentId, result.StudentId);
        Assert.Equal("student", result.DisplayName);
        Assert.Equal(student.Email, result.Email);
        var json = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("firstName", json);
        Assert.DoesNotContain("lastName", json);
        Assert.DoesNotContain("phoneNumber", json);
        Assert.Equal(
            StudentStatus.Active.ToString(),
            result.Status);

        var agreementResult =
            Assert.Single(result.Agreements);

        Assert.Equal(
            agreement.Id.Value,
            agreementResult.TutoringAgreementId);

        Assert.Equal(
            "Mathematics",
            agreementResult.Subject);

        Assert.Equal(
            100m,
            agreementResult.HourlyRate);
        Assert.Equal(agreement.AgreementTitle.Value, agreementResult.Title);
        Assert.Equal("Active", agreementResult.Status);
        Assert.Equal("PLN", agreementResult.Currency);
    }

    [Fact]
    public async Task GetAssignedStudents_WithMultipleAgreementsForSameStudent_ShouldReturnSingleStudentWithAllAgreements()
    {
        var tutor = await CreateTutorAsync(
            "tutor@test.pl",
            "tutor");

        var student = await CreateStudentAsync(
            "student@test.pl",
            "student");

        var firstAgreement = await CreateAgreementAsync(
            tutor.Email,
            student.Email);

        var secondAgreement = await CreateAgreementAsync(
            tutor.Email,
            student.Email);

        var response = await Client.SendAsync(
            CreateAuthorizedRequest(
                HttpMethod.Get,
                Endpoint,
                tutor.AccessToken));

        Assert.Equal(
            HttpStatusCode.OK,
            response.StatusCode);

        var students = await response.Content
            .ReadFromJsonAsync<List<AssignedStudentResponse>>();

        var result = Assert.Single(students!);

        Assert.Equal(
            student.StudentId,
            result.StudentId);

        Assert.Equal(
            2,
            result.Agreements.Count);

        Assert.Contains(
            result.Agreements,
            agreement =>
                agreement.TutoringAgreementId ==
                firstAgreement.Id.Value);

        Assert.Contains(
            result.Agreements,
            agreement =>
                agreement.TutoringAgreementId ==
                secondAgreement.Id.Value);
    }

    [Fact]
    public async Task GetAssignedStudents_ForStudentWithoutAccount_ShouldReturnNullEmail()
    {
        var tutor = await CreateTutorAsync(
            "tutor@test.pl",
            "tutor");

        var managedStudentId =
            await CreateManagedStudentAsync(
                "Managed Student");

        var agreement = await CreateAgreementAsync(
            tutor.Email,
            managedStudentId);

        var response = await Client.SendAsync(
            CreateAuthorizedRequest(
                HttpMethod.Get,
                Endpoint,
                tutor.AccessToken));

        Assert.Equal(
            HttpStatusCode.OK,
            response.StatusCode);

        var students = await response.Content
            .ReadFromJsonAsync<List<AssignedStudentResponse>>();

        var result = Assert.Single(students!);

        Assert.Equal(
            managedStudentId,
            result.StudentId);

        Assert.Equal(
            "Managed Student",
            result.DisplayName);
        Assert.Null(result.Email);

        Assert.Equal(
            StudentStatus.Active.ToString(),
            result.Status);

        var agreementResult =
            Assert.Single(result.Agreements);

        Assert.Equal(
            agreement.Id.Value,
            agreementResult.TutoringAgreementId);
    }

    [Fact]
    public async Task GetAssignedStudents_WithRegisteredAndManagedStudents_ShouldReturnBoth()
    {
        var tutor = await CreateTutorAsync(
            "tutor@test.pl",
            "tutor");

        var registeredStudent =
            await CreateStudentAsync(
                "student@test.pl",
                "student");

        var managedStudentId =
            await CreateManagedStudentAsync(
                "Managed Student");

        await CreateAgreementAsync(
            tutor.Email,
            registeredStudent.Email);

        await CreateAgreementAsync(
            tutor.Email,
            managedStudentId);

        var response = await Client.SendAsync(
            CreateAuthorizedRequest(
                HttpMethod.Get,
                Endpoint,
                tutor.AccessToken));

        Assert.Equal(
            HttpStatusCode.OK,
            response.StatusCode);

        var students = await response.Content
            .ReadFromJsonAsync<List<AssignedStudentResponse>>();

        Assert.NotNull(students);
        Assert.Equal(2, students.Count);

        var registered = students.Single(item =>
            item.StudentId ==
            registeredStudent.StudentId);

        Assert.Equal(
            "student",
            registered.DisplayName);

        Assert.Equal(
            registeredStudent.Email,
            registered.Email);

        Assert.Single(registered.Agreements);

        var managed = students.Single(item =>
            item.StudentId ==
            managedStudentId);

        Assert.Equal(
            "Managed Student",
            managed.DisplayName);
        Assert.Null(managed.Email);

        Assert.Single(managed.Agreements);
    }

    [Fact]
    public async Task GetAssignedStudents_ShouldReturnOnlyStudentsAssignedToAuthenticatedTutor()
    {
        var tutorA = await CreateTutorAsync(
            "tutor-a@test.pl",
            "tutor-a");

        var student1 = await CreateStudentAsync(
            "student-1@test.pl",
            "student-1");

        var student2 = await CreateStudentAsync(
            "student-2@test.pl",
            "student-2");

        var tutorB = await CreateTutorAsync(
            "tutor-b@test.pl",
            "tutor-b");

        var student3 = await CreateStudentAsync(
            "student-3@test.pl",
            "student-3");

        await CreateAgreementAsync(
            tutorA.Email,
            student1.Email);

        await CreateAgreementAsync(
            tutorA.Email,
            student2.Email);

        await CreateAgreementAsync(
            tutorB.Email,
            student3.Email);

        var response = await Client.SendAsync(
            CreateAuthorizedRequest(
                HttpMethod.Get,
                Endpoint,
                tutorA.AccessToken));

        Assert.Equal(
            HttpStatusCode.OK,
            response.StatusCode);

        var students = await response.Content
            .ReadFromJsonAsync<List<AssignedStudentResponse>>();

        Assert.NotNull(students);

        Assert.Equal(
            new[]
            {
                student1.StudentId,
                student2.StudentId
            }.OrderBy(id => id),
            students!
                .Select(student => student.StudentId)
                .OrderBy(id => id));

        Assert.DoesNotContain(
            students,
            student =>
                student.StudentId ==
                student3.StudentId);
    }

    [Fact]
    public async Task GetAssignedStudents_ShouldExcludeEndedAgreements()
    {
        var tutor = await CreateTutorAsync(
            "tutor@test.pl",
            "tutor");

        var activeStudent = await CreateStudentAsync(
            "active@test.pl",
            "active");

        var endedStudent = await CreateStudentAsync(
            "ended@test.pl",
            "ended");

        await CreateAgreementAsync(
            tutor.Email,
            activeStudent.Email);

        var endedAgreement =
            await CreateAgreementAsync(
                tutor.Email,
                endedStudent.Email);

        await ExecuteDbAsync(async dbContext =>
        {
            var agreement =
                await dbContext.TutoringAgreements
                    .SingleAsync(item =>
                        item.Id == endedAgreement.Id);

            dbContext.Entry(agreement)
                .Property(item => item.Status)
                .CurrentValue =
                    AgreementStatus.Ended;

            await dbContext.SaveChangesAsync();
        });

        var response = await Client.SendAsync(
            CreateAuthorizedRequest(
                HttpMethod.Get,
                Endpoint,
                tutor.AccessToken));

        Assert.Equal(
            HttpStatusCode.OK,
            response.StatusCode);

        var students = await response.Content
            .ReadFromJsonAsync<List<AssignedStudentResponse>>();

        var result = Assert.Single(students!);

        Assert.Equal(
            activeStudent.StudentId,
            result.StudentId);

        Assert.Single(result.Agreements);
    }

    private async Task<TestTutor> CreateTutorAsync(
        string email,
        string userName)
    {
        var response = await Client.PostAsJsonAsync(
            "/api/auth/register/tutor",
            new
            {
                Email = email,
                UserName = userName,
                Password,
            });

        Assert.Equal(
            HttpStatusCode.Created,
            response.StatusCode);

        await ConfirmEmailAsync(
            await GetVerificationTokenAsync(email));

        var accessToken =
            (await LoginAsync(email, Password))
            .Login.AccessToken;

        var tutorId =
            await ExecuteDbAsync(dbContext =>
                dbContext.Tutors
                    .Where(tutor =>
                        tutor.Account.Email.Value ==
                        email)
                    .Select(tutor =>
                        tutor.Id.Value)
                    .SingleAsync());

        return new TestTutor(
            email,
            accessToken,
            tutorId);
    }

    private async Task<TestStudent> CreateStudentAsync(
        string email,
        string userName)
    {
        var response =
            await Client.PostAsJsonAsync(
                "/api/auth/register/student",
                new
                {
                    Is16OrOlder = true,
                    Email = email,
                    Username = userName,
                    Password
                });

        Assert.Equal(
            HttpStatusCode.Created,
            response.StatusCode);

        await ConfirmEmailAsync(
            await GetVerificationTokenAsync(email));

        var accessToken =
            (await LoginAsync(email, Password))
            .Login.AccessToken;

        using var request =
            CreateAuthorizedRequest(
                HttpMethod.Put,
                "/api/users/me/profile",
                accessToken,
                new
                {
                    UserName = userName,
                });

        var profileResponse =
            await Client.SendAsync(request);

        Assert.Equal(
            HttpStatusCode.NoContent,
            profileResponse.StatusCode);

        var studentId =
            await ExecuteDbAsync(dbContext =>
                dbContext.Students
                    .Where(student =>
                        student.Account != null &&
                        student.Account.Email.Value ==
                        email)
                    .Select(student =>
                        student.Id.Value)
                    .SingleAsync());

        return new TestStudent(
            email,
            accessToken,
            studentId);
    }

    private async Task<Guid> CreateManagedStudentAsync(
        string displayName)
    {
        return await ExecuteDbAsync(
            async dbContext =>
            {
                var student = new Student(
                    new StudentDisplayName(
                        displayName),
                    DateTimeOffset.UtcNow);

                dbContext.Students.Add(student);

                await dbContext.SaveChangesAsync();

                return student.Id.Value;
            });
    }

    private async Task<TutoringAgreement> CreateAgreementAsync(
        string tutorEmail,
        string studentEmail)
    {
        var studentId =
            await ExecuteDbAsync(dbContext =>
                dbContext.Students
                    .Where(student =>
                        student.Account != null &&
                        student.Account.Email.Value ==
                        studentEmail)
                    .Select(student =>
                        student.Id.Value)
                    .SingleAsync());

        return await CreateAgreementAsync(
            tutorEmail,
            studentId);
    }

    private async Task<TutoringAgreement> CreateAgreementAsync(
        string tutorEmail,
        Guid studentId)
    {
        return await ExecuteDbAsync(
            async dbContext =>
            {
                var tutorId =
                    await dbContext.Tutors
                        .Where(tutor =>
                            tutor.Account.Email.Value ==
                            tutorEmail)
                        .Select(tutor =>
                            tutor.Id)
                        .SingleAsync();

                const string testTitle =
                    "Test Agreement Title";

                var agreement =
                    new TutoringAgreement(
                        tutorId,
                        new StudentId(studentId),
                        new Subject("Mathematics"),
                        new HourlyRate(
                            new Money(
                                100,
                                new Currency("PLN"))),
                        new AgreementTitle(testTitle),
                        DateTimeOffset.UtcNow);

                dbContext.TutoringAgreements.Add(
                    agreement);

                await dbContext.SaveChangesAsync();

                return agreement;
            });
    }

    private sealed record TestTutor(
        string Email,
        string AccessToken,
        Guid TutorId);

    private sealed record TestStudent(
        string Email,
        string AccessToken,
        Guid StudentId);
}

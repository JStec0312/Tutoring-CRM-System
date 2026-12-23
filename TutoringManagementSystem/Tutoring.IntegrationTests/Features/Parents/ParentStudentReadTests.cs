using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tutoring.Api.Features.LearningMaterials.GetLearningMaterials;
using Tutoring.Api.Features.Students.GetStudentAgreements;
using Tutoring.Api.Features.Students.GetStudentCharges;
using Tutoring.Api.Features.Students.GetStudentLessons;
using Tutoring.Domain.Billing;
using Tutoring.Domain.Identity;
using Tutoring.Domain.LearningMaterials;
using Tutoring.Domain.Lessons;
using Tutoring.Domain.Parents;
using Tutoring.Domain.Students;
using Tutoring.Domain.TutoringAgreements;
using Tutoring.Infrastructure.FileStorage;
using Tutoring.IntegrationTests.Infrastructure;

namespace Tutoring.IntegrationTests.Features.Parents;

[Collection(IntegrationTestCollection.Name)]
public sealed class ParentStudentReadTests(IntegrationTestFixture fixture) : LessonIntegrationTestBase(fixture)
{
    protected override DateTimeOffset AgreementCreatedAtUtc { get; } = DateTimeOffset.UtcNow.AddDays(-30);
    private static readonly byte[] FileBytes = "%PDF-1.7\nParent download"u8.ToArray();

    [Fact]
    public async Task LinkedParent_ReadsStudentLessonsMaterialsAndPayments_WithoutPrivateFields()
    {
        var context = await CreateContextAsync();
        var outsider = await CreateStudentAsync("other-student@test.pl", "other-student");
        await CreateAgreementAsync(context.Tutor.Email, outsider.StudentId);
        var basePath = BasePath(context.Student.StudentId);

        using var agreementsResponse = await GetAsync(basePath + "/agreements", context.Token);
        Assert.Equal(HttpStatusCode.OK, agreementsResponse.StatusCode);
        var agreements = (await agreementsResponse.Content.ReadFromJsonAsync<StudentAgreementResponse[]>())!;
        Assert.Equal(context.AgreementId, Assert.Single(agreements).AgreementId);
        Assert.DoesNotContain("Tutor private note", await agreementsResponse.Content.ReadAsStringAsync());

        using var lessonsResponse = await GetAsync(basePath + $"/agreements/{context.AgreementId}/lessons", context.Token);
        Assert.Equal(HttpStatusCode.OK, lessonsResponse.StatusCode);
        var lessons = (await lessonsResponse.Content.ReadFromJsonAsync<StudentLessonResponse[]>())!;
        Assert.Equal(2, lessons.Length);
        Assert.Contains(lessons, lesson => lesson.PlannedTopic == "Quadratic equations");
        Assert.DoesNotContain("Private lesson note", await lessonsResponse.Content.ReadAsStringAsync());

        using var chargesResponse = await GetAsync(basePath + $"/agreements/{context.AgreementId}/charges", context.Token);
        Assert.Equal(HttpStatusCode.OK, chargesResponse.StatusCode);
        var charges = (await chargesResponse.Content.ReadFromJsonAsync<StudentChargeResponse[]>())!;
        Assert.Equal(2, charges.Length);
        Assert.NotNull(Assert.Single(charges, charge => charge.Amount == 80).PaidAtUtc);
        var unpaid = Assert.Single(charges, charge => charge.Amount == 25);
        Assert.Null(unpaid.PaidAtUtc);
        Assert.Equal("EUR", unpaid.Currency);

        using var materialsResponse = await GetAsync($"/api/learning-materials?tutoringAgreementId={context.AgreementId}", context.Token);
        Assert.Equal(HttpStatusCode.OK, materialsResponse.StatusCode);
        var materials = (await materialsResponse.Content.ReadFromJsonAsync<LearningMaterialResponse[]>())!;
        Assert.Equal(context.MaterialId, Assert.Single(materials).MaterialId);
        var materialJson = await materialsResponse.Content.ReadAsStringAsync();
        Assert.DoesNotContain("storageLocation", materialJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("uploadedByUserAccountId", materialJson, StringComparison.OrdinalIgnoreCase);

        using var download = await GetAsync($"/api/learning-materials/{context.MaterialId}/download", context.Token);
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal(FileBytes, await download.Content.ReadAsByteArrayAsync());
        Assert.Equal("application/pdf", download.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", download.Content.Headers.ContentDisposition?.DispositionType);
        Assert.True(download.Headers.CacheControl?.NoStore);
    }

    [Fact]
    public async Task UnlinkedAndMissingStudentsOrAgreements_AreNotAccessible()
    {
        var context = await CreateContextAsync();
        var foreign = await CreateStudentAsync("foreign@test.pl", "foreign");
        var agreementId = await CreateAgreementAsync(context.Tutor.Email, foreign.StudentId);
        foreach (var studentId in new[] { foreign.StudentId, Guid.NewGuid() })
        {
            foreach (var suffix in new[] { "/agreements", $"/agreements/{context.AgreementId}/lessons", $"/agreements/{context.AgreementId}/charges" })
            {
                using var denied = await GetAsync(BasePath(studentId) + suffix, context.Token);
                Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
                await AssertProblemCodeAsync(denied, "Students.NotFound");
            }
        }
        foreach (var id in new[] { agreementId, Guid.NewGuid() })
        {
            foreach (var suffix in new[] { "lessons", "charges" })
            {
                using var denied = await GetAsync(BasePath(context.Student.StudentId) + $"/agreements/{id}/{suffix}", context.Token);
                Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
                await AssertProblemCodeAsync(denied, "Students.AgreementNotFound");
            }
        }
        var otherParent = await CreateParentAsync("outsider-parent@test.pl");
        using var foreignMaterials = await GetAsync($"/api/learning-materials?tutoringAgreementId={context.AgreementId}", otherParent.Token);
        using var foreignDownload = await GetAsync($"/api/learning-materials/{context.MaterialId}/download", otherParent.Token);
        Assert.Equal(HttpStatusCode.NotFound, foreignMaterials.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, foreignDownload.StatusCode);
    }

    [Theory]
    [InlineData("unlinked")]
    [InlineData("archived")]
    [InlineData("deleted-student")]
    public async Task RemovedOrInactiveConnection_RevokesAllReads(string reason)
    {
        var context = await CreateContextAsync();
        // First read successfully, then check the next request revalidates the connection.
        using var initial = await GetAsync(BasePath(context.Student.StudentId) + "/agreements", context.Token);
        Assert.Equal(HttpStatusCode.OK, initial.StatusCode);
        await ExecuteDbAsync(async db =>
        {
            if (reason == "unlinked")
                await db.ParentStudentLinks.ExecuteDeleteAsync();
            else
            {
                var student = await db.Students.Include(x => x.Account).SingleAsync(x => x.Id == new StudentId(context.Student.StudentId));
                if (reason == "archived") student.Anonymize();
                else student.Account!.Delete();
                await db.SaveChangesAsync();
            }
        });
        foreach (var path in ReadPaths(context))
        {
            using var denied = await GetAsync(path, context.Token);
            Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
        }
    }

    [Theory]
    [InlineData(MaterialStatus.Archived)]
    [InlineData(MaterialStatus.Deleted)]
    public async Task UnavailableMaterial_IsNeitherListedNorDownloadable(MaterialStatus status)
    {
        var context = await CreateContextAsync();
        await ExecuteDbAsync(async db =>
        {
            await db.LearningMaterials.ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Status, status));
        });
        using var list = await GetAsync($"/api/learning-materials?tutoringAgreementId={context.AgreementId}", context.Token);
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Empty((await list.Content.ReadFromJsonAsync<LearningMaterialResponse[]>())!);
        using var download = await GetAsync($"/api/learning-materials/{context.MaterialId}/download", context.Token);
        Assert.Equal(HttpStatusCode.NotFound, download.StatusCode);
    }

    [Fact]
    public async Task ParentCannotUseStudentSelfEndpointsOrMutateChildData()
    {
        var context = await CreateContextAsync();
        var writes = new[]
        {
            (HttpMethod.Post, $"/api/lessons/{context.LessonId}/cancel"),
            (HttpMethod.Post, "/api/learning-materials"),
            (HttpMethod.Put, $"/api/learning-materials/{context.MaterialId}/lesson"),
            (HttpMethod.Delete, $"/api/learning-materials/{context.MaterialId}"),
            (HttpMethod.Put, $"/api/tutors/me/lessons/{context.LessonId}/status"),
            (HttpMethod.Post, $"/api/tutors/me/lesson-charges/{context.ChargeId}/mark-paid"),
            (HttpMethod.Post, $"/api/tutors/me/lesson-charges/{context.ChargeId}/mark-unpaid"),
        };
        foreach (var (method, path) in writes)
        {
            using var request = CreateAuthorizedRequest(method, path, context.Token);
            request.Content = JsonContent.Create(new { reason = "Parent attempt", lessonId = context.LessonId });
            if (path == "/api/learning-materials")
            {
                var form = new MultipartFormDataContent();
                form.Add(new StringContent(context.AgreementId.ToString()), "TutoringAgreementId");
                form.Add(new StringContent("Parent attempt"), "Title");
                form.Add(new ByteArrayContent(FileBytes), "File", "worksheet.pdf");
                request.Content.Dispose();
                request.Content = form;
            }
            using var denied = await Client.SendAsync(request);
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        }
        using var self = await GetAsync("/api/students/me/agreements", context.Token);
        Assert.Equal(HttpStatusCode.Forbidden, self.StatusCode);
        Assert.Equal(MaterialStatus.Draft, await ExecuteDbAsync(db => db.LearningMaterials.Select(x => x.Status).SingleAsync()));
        Assert.All(await ExecuteDbAsync(db => db.Lessons.ToListAsync()), lesson => Assert.Equal(LessonStatus.Scheduled, lesson.Status));
    }

    [Fact]
    public async Task ParentRoutesRequireParentRole_AndAllReadsRequireAuthentication()
    {
        var context = await CreateContextAsync();
        foreach (var path in ReadPaths(context))
        {
            using var anonymous = await Client.GetAsync(path);
            Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
            if (path.StartsWith("/api/parents/"))
            {
                using var student = await GetAsync(path, context.Student.AccessToken);
                using var tutor = await GetAsync(path, context.Tutor.AccessToken);
                Assert.Equal(HttpStatusCode.Forbidden, student.StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, tutor.StatusCode);
            }
        }
    }

    [Fact]
    public async Task LinkedStudentWithoutAgreementsOrAgreementWithoutData_ReturnsEmptyArrays()
    {
        var parent = await CreateParentAsync("empty-parent@test.pl");
        var student = await CreateStudentAsync("empty-child@test.pl", "empty-child");
        await AddLinkAsync(parent.AccountId, student.StudentId);
        using var agreements = await GetAsync(BasePath(student.StudentId) + "/agreements", parent.Token);
        Assert.Equal(HttpStatusCode.OK, agreements.StatusCode);
        Assert.Equal("[]", await agreements.Content.ReadAsStringAsync());
        var tutor = await CreateTutorAsync("empty-tutor@test.pl", "empty-tutor");
        var agreementId = await CreateAgreementAsync(tutor.Email, student.StudentId);
        foreach (var path in new[] { BasePath(student.StudentId) + $"/agreements/{agreementId}/lessons",
            BasePath(student.StudentId) + $"/agreements/{agreementId}/charges", $"/api/learning-materials?tutoringAgreementId={agreementId}" })
        {
            using var response = await GetAsync(path, parent.Token);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("[]", await response.Content.ReadAsStringAsync());
        }
    }

    private async Task<Context> CreateContextAsync()
    {
        var parent = await CreateParentAsync("reading-parent@test.pl");
        var student = await CreateStudentAsync("reading-child@test.pl", "reading-child");
        var tutor = await CreateTutorAsync("reading-tutor@test.pl", "reading-tutor");
        await AddLinkAsync(parent.AccountId, student.StudentId);
        var agreementId = await CreateAgreementAsync(tutor.Email, student.StudentId);
        var start = DateTimeOffset.UtcNow.AddDays(1);
        var lessonId = await CreateLessonAsync(agreementId, start, start.AddHours(1));
        var otherLesson = await CreateLessonAsync(agreementId, start.AddDays(1), start.AddDays(1).AddHours(1));
        using var file = new MemoryStream(FileBytes);
        var location = await Fixture.Services.GetRequiredService<IFileStorage>().SaveAsync(file, ".pdf", default);
        return await ExecuteDbAsync(async db =>
        {
            var lesson = await db.Lessons.SingleAsync(x => x.Id == new LessonId(lessonId));
            lesson.SetPlannedTopic("Quadratic equations");
            var agreement = await db.TutoringAgreements.SingleAsync(x => x.Id == new TutoringAgreementId(agreementId));
            agreement.UpdateTutoringAgreementDetails(null, "Tutor private note");
            var billing = new BillingAccount(agreement.Id, AgreementCreatedAtUtc);
            var paid = billing.AddLessonCharge(lesson.Id, new Money(80, new Currency("PLN")), AgreementCreatedAtUtc);
            billing.MarkChargeAsPaid(paid.Id, DateTimeOffset.UtcNow, null);
            var unpaid = billing.AddLessonCharge(new LessonId(otherLesson), new Money(25, new Currency("EUR")), AgreementCreatedAtUtc);
            db.BillingAccounts.Add(billing);
            db.LessonNotes.Add(new LessonNote(lesson.Id, "Private lesson note", "Private covered topics", "Private student progress"));
            var uploaderId = await db.UserAccounts.Where(account => account.Email.Value == tutor.Email)
                .Select(account => account.Id).SingleAsync();
            var material = new LearningMaterial(agreement.Id, lesson.Id, uploaderId, "Shared worksheet",
                new FileDescriptor("worksheet.pdf", "application/pdf", new FileSize(FileBytes.Length), new StorageLocation(location)), AgreementCreatedAtUtc);
            db.LearningMaterials.Add(material);
            await db.SaveChangesAsync();
            return new Context(parent.Token, student, tutor, agreementId, lessonId, material.Id.Value, unpaid.Id.Value);
        });
    }
    private async Task<(UserAccountId AccountId, string Token)> CreateParentAsync(string email)
    {
        using var response = await Client.PostAsJsonAsync("/api/auth/register/parent", new { Email = email, Password = "Password123!", UserName = email.Split('@')[0] });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        await ConfirmEmailAsync(await GetVerificationTokenAsync(email));
        var session = await LoginAsync(email, "Password123!");
        var accountId = await ExecuteDbAsync(db => db.UserAccounts.Where(x => x.Email.Value == email).Select(x => x.Id).SingleAsync());
        return (accountId, session.Login.AccessToken);
    }
    private Task AddLinkAsync(UserAccountId parent, Guid studentId) => ExecuteDbAsync(async db =>
    {
        db.ParentStudentLinks.Add(new ParentStudentLink(parent, new StudentId(studentId), AgreementCreatedAtUtc));
        await db.SaveChangesAsync();
    });
    private static string BasePath(Guid studentId) => $"/api/parents/me/students/{studentId}";
    private static string[] ReadPaths(Context context) => [
        BasePath(context.Student.StudentId) + "/agreements",
        BasePath(context.Student.StudentId) + $"/agreements/{context.AgreementId}/lessons",
        BasePath(context.Student.StudentId) + $"/agreements/{context.AgreementId}/charges",
        $"/api/learning-materials?tutoringAgreementId={context.AgreementId}",
        $"/api/learning-materials/{context.MaterialId}/download"
    ];
    private async Task<HttpResponseMessage> GetAsync(string path, string token)
    {
        using var request = CreateAuthorizedRequest(HttpMethod.Get, path, token);
        return await Client.SendAsync(request);
    }
    private sealed record Context(string Token, TestStudent Student, TestTutor Tutor,
        Guid AgreementId, Guid LessonId, Guid MaterialId, Guid ChargeId);
}

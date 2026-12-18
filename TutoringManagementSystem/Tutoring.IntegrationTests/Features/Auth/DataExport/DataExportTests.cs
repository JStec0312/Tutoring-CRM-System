using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tutoring.Domain.Billing;
using Tutoring.Domain.Common;
using Tutoring.Domain.Identity;
using Tutoring.Domain.LearningMaterials;
using Tutoring.Domain.LessonSeries;
using Tutoring.Domain.StudentInvitations;
using Tutoring.Domain.Students;
using Tutoring.Domain.Tutors;
using Tutoring.Domain.Lessons;
using Tutoring.Domain.TutoringAgreements;
using Tutoring.IntegrationTests.Infrastructure;

namespace Tutoring.IntegrationTests.Features.Auth.DataExport;

[Collection(IntegrationTestCollection.Name)]
public sealed class DataExportTests(IntegrationTestFixture fixture) : LessonIntegrationTestBase(fixture)
{
    protected override DateTimeOffset AgreementCreatedAtUtc => new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Export_WithoutAuthentication_ReturnsUnauthorized()
    {
        var response = await Client.GetAsync("/api/auth/data-export");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Export_NewStudent_ReturnsOwnAccountAndEmptySectionsWithoutSecrets()
    {
        var student = await CreateStudentAsync("export@test.pl", "export");
        await CreateStudentAsync("unrelated@test.pl", "unrelated");
        using var request = CreateAuthorizedRequest(HttpMethod.Get, "/api/auth/data-export", student.AccessToken);
        var response = await Client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl!.NoStore);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition!.DispositionType);
        Assert.Equal("application/json", response.Content.Headers.ContentType!.MediaType);
        var text = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(text);
        var root = document.RootElement;
        Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("export@test.pl", root.GetProperty("account").GetProperty("email").GetString());
        Assert.Single(root.GetProperty("students").EnumerateArray());
        Assert.Single(root.GetProperty("sessions").EnumerateArray());
        foreach (var section in new[] { "tutors", "agreements", "lessons", "series", "billingAccounts", "charges", "payments", "invitations", "materials", "materialAssignments" })
        {
            Assert.Empty(root.GetProperty(section).EnumerateArray());
        }
        foreach (var secret in new[] { "unrelated@test.pl", "passwordHash", "tokenHash", "storageLocation", "privateNotes", "sceneJson", "Password123!" })
        {
            Assert.DoesNotContain(secret, text);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Export_Participant_IncludesOwnHistoryAndBillingButExcludesOtherAgreement(bool asTutor)
    {
        var tutor = await CreateTutorAsync("tutor@test.pl", "tutor");
        var student = await CreateStudentAsync("student@test.pl", "student");
        var outsider = await CreateTutorAsync("outsider@test.pl", "outsider");
        var otherStudent = await CreateStudentAsync("other@test.pl", "other");
        var agreementId = await CreateAgreementAsync(tutor.Email, student.StudentId);
        var otherAgreementId = await CreateAgreementAsync(outsider.Email, otherStudent.StudentId);
        var lessonId = await CreateLessonAsync(agreementId, AgreementCreatedAtUtc.AddDays(1), AgreementCreatedAtUtc.AddDays(1).AddHours(1));
        var otherLessonId = await CreateLessonAsync(otherAgreementId, AgreementCreatedAtUtc.AddDays(2), AgreementCreatedAtUtc.AddDays(2).AddHours(1));
        await ExecuteDbAsync(async db =>
        {
            var billing = new BillingAccount(new TutoringAgreementId(agreementId), AgreementCreatedAtUtc);
            var charge = billing.AddLessonCharge(new LessonId(lessonId), new Money(100, new Currency("PLN")), AgreementCreatedAtUtc);
            billing.MarkChargeAsPaid(charge.Id, AgreementCreatedAtUtc, null);
            db.BillingAccounts.Add(billing);
            db.LessonNotes.Add(new LessonNote(new LessonId(lessonId), "private topic", "private content", "private progress"));
            await db.SaveChangesAsync();
        });
        var token = student.AccessToken;
        if (asTutor)
        {
            token = tutor.AccessToken;
        }
        using var request = CreateAuthorizedRequest(HttpMethod.Get, "/api/auth/data-export?accountId=" + otherStudent.StudentId, token);
        var response = await Client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(text);
        var root = document.RootElement;
        Assert.Equal(agreementId, Assert.Single(root.GetProperty("agreements").EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Equal(lessonId, Assert.Single(root.GetProperty("lessons").EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Equal(100, Assert.Single(root.GetProperty("payments").EnumerateArray()).GetProperty("amount").GetDecimal());
        Assert.Single(root.GetProperty("charges").EnumerateArray());
        Assert.DoesNotContain(otherAgreementId.ToString(), text);
        Assert.DoesNotContain(otherLessonId.ToString(), text);
        Assert.DoesNotContain("private progress", text);
        Assert.DoesNotContain("outsider@test.pl", text);
        Assert.DoesNotContain("tokenHash", text);
    }
    [Fact]
    public async Task Export_DualRole_IncludesInvitationsSeriesMaterialsAndNullableFields()
    {
        var tutor = await CreateTutorAsync("dual@test.pl", "dual");
        var student = await CreateStudentAsync("recipient@test.pl", "recipient");
        var agreementId = await CreateAgreementAsync(tutor.Email, student.StudentId);
        var lessonId = await CreateLessonAsync(agreementId, AgreementCreatedAtUtc.AddDays(1), AgreementCreatedAtUtc.AddDays(1).AddHours(1));
        await ExecuteDbAsync(async db =>
        {
            var account = await db.UserAccounts.Include(x => x.RoleAssignments).SingleAsync(x => x.Email.Value == tutor.Email);
            account.AssignRole(UserRole.Student);
            db.Students.Add(new Student(account.Id, new StudentDisplayName("dual student"), AgreementCreatedAtUtc));
            var tutorProfile = await db.Tutors.SingleAsync(x => x.UserAccountId == account.Id);
            var agreement = await db.TutoringAgreements.SingleAsync(x => x.Id == new TutoringAgreementId(agreementId));
            agreement.UpdateHourlyRate(null);
            agreement.UpdateTutoringAgreementDetails(null, "excluded private agreement note");
            agreement.Deactivate();
            db.StudentInvitations.Add(new StudentInvitation(tutorProfile.Id, new EmailAddress("recipient@test.pl"),
                "excluded-invitation-hash", new AgreementTitle("Invitation"), null, new Subject("Math"),
                AgreementCreatedAtUtc.AddDays(7), AgreementCreatedAtUtc));
            db.LessonSeries.Add(new LessonSeries(agreement.Id, DayOfWeek.Monday, new TimeOnly(12, 0),
                TimeSpan.FromHours(1), new DateOnly(2026, 1, 1), null, AgreementCreatedAtUtc));
            var material = new LearningMaterial(agreement.Id, new LessonId(lessonId), account.Id, "Worksheet",
                new FileDescriptor("worksheet.pdf", "application/pdf", new FileSize(100),
                    new StorageLocation("excluded/storage/path")), AgreementCreatedAtUtc);
            db.LearningMaterials.Add(material);
            var assignment = (MaterialAssignment)Activator.CreateInstance(typeof(MaterialAssignment), nonPublic: true)!;
            db.MaterialAssignments.Add(assignment);
            db.Entry(assignment).Property(x => x.LearningMaterialId).CurrentValue = material.Id;
            db.Entry(assignment).Property(x => x.TutoringAgreementId).CurrentValue = agreement.Id;
            db.Entry(assignment).Property(x => x.LessonId).CurrentValue = new LessonId(lessonId);
            db.Entry(assignment).Property(x => x.AssignedAtUtc).CurrentValue = AgreementCreatedAtUtc;
            await db.SaveChangesAsync();
        });
        using var request = CreateAuthorizedRequest(HttpMethod.Get, "/api/auth/data-export", tutor.AccessToken);
        var response = await Client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(text);
        var root = document.RootElement;
        Assert.Equal(2, root.GetProperty("roles").GetArrayLength());
        Assert.Single(root.GetProperty("students").EnumerateArray());
        Assert.Single(root.GetProperty("tutors").EnumerateArray());
        Assert.Single(root.GetProperty("series").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, Assert.Single(root.GetProperty("agreements").EnumerateArray()).GetProperty("hourlyRate").ValueKind);
        Assert.Equal(JsonValueKind.Null, Assert.Single(root.GetProperty("invitations").EnumerateArray()).GetProperty("hourlyRate").ValueKind);
        Assert.Equal(lessonId, Assert.Single(root.GetProperty("materialAssignments").EnumerateArray()).GetProperty("lessonId").GetGuid());
        Assert.Equal("worksheet.pdf", Assert.Single(root.GetProperty("materials").EnumerateArray()).GetProperty("fileName").GetString());
        Assert.DoesNotContain("excluded", text);
        Assert.DoesNotContain("recipient@test.pl", text);

        using var recipientRequest = CreateAuthorizedRequest(HttpMethod.Get, "/api/auth/data-export", student.AccessToken);
        var recipientResponse = await Client.SendAsync(recipientRequest);
        Assert.Equal(HttpStatusCode.OK, recipientResponse.StatusCode);
        using var recipientDocument = JsonDocument.Parse(await recipientResponse.Content.ReadAsStringAsync());
        Assert.Single(recipientDocument.RootElement.GetProperty("invitations").EnumerateArray());
        Assert.Empty(recipientDocument.RootElement.GetProperty("materials").EnumerateArray());
        Assert.Single(recipientDocument.RootElement.GetProperty("materialAssignments").EnumerateArray());
    }

}


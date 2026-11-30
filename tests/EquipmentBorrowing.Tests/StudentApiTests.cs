using System.Net;
using System.Net.Http.Json;
using EquipmentBorrowing.Api.DTOs;
using EquipmentBorrowing.Domain;
using EquipmentBorrowing.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace EquipmentBorrowing.Tests;

[Collection("Lab 6 database")]
public class StudentApiTests
{
    [Fact]
    public async Task TC6_U12_RegisterStudentCreatesEligibleRecord()
    {
        var connectionString =
            Environment.GetEnvironmentVariable("EQUIPMENT_BORROWING_DB_CONN");

        Assert.False(string.IsNullOrWhiteSpace(connectionString),
            "Set EQUIPMENT_BORROWING_DB_CONN before running this test.");
        Assert.Equal("equipbrrw_lab6test",
            new NpgsqlConnectionStringBuilder(connectionString).Database);

        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        await using (var seedScope = factory.Services.CreateAsyncScope())
        {
            var db = seedScope.ServiceProvider
                .GetRequiredService<EquipmentBorrowingDbContext>();
            Assert.Equal("equipbrrw_lab6test", db.Database.GetDbConnection().Database);

            await using var transaction = await db.Database.BeginTransactionAsync();
            await db.Borrowings.ExecuteDeleteAsync();
            await db.Students.ExecuteDeleteAsync();

            db.Students.AddRange(
                new Student(0, "ST-100", "Ada"),
                new Student(0, "ST-200", "Ben", isEligible: false),
                new Student(0, "ST-300", "Cara"),
                new Student(0, "ST-400", "Dani"));

            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        var request = new CreateStudentRequest(
            "ST-500", "Student 500", "student500@example.test");

        using var created = await client.PostAsJsonAsync("/api/v1/students", request);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var student = Assert.IsType<StudentResponse>(
            await created.Content.ReadFromJsonAsync<StudentResponse>());
        Assert.True(student.Id > 0);
        Assert.Equal(request.StudentNumber, student.StudentNumber);
        Assert.Equal(request.FullName, student.FullName);
        Assert.Equal(request.Contact, student.Contact);
        Assert.True(student.IsEligible);

        var location = Assert.IsType<Uri>(created.Headers.Location);
        using var retrieved = await client.GetAsync(location);
        Assert.Equal(HttpStatusCode.OK, retrieved.StatusCode);
        Assert.Equal(student,
            await retrieved.Content.ReadFromJsonAsync<StudentResponse>());

        await using var readScope = factory.Services.CreateAsyncScope();
        var readDb = readScope.ServiceProvider
            .GetRequiredService<EquipmentBorrowingDbContext>();

        var saved = await readDb.Students.AsNoTracking()
            .SingleAsync(item => item.StudentNumber == "ST-500");

        Assert.Equal(student.Id, saved.Id);
        Assert.Equal(request.FullName, saved.Name);
        Assert.Equal(request.Contact, saved.ContactInfo);
        Assert.True(saved.IsEligible);
        Assert.Equal(5, await readDb.Students.CountAsync());
    }

    [Fact]
    public async Task TC6_U13_UpdateStudentPreservesIdentityAndBorrowingHistory()
    {
        var connectionString =
            Environment.GetEnvironmentVariable("EQUIPMENT_BORROWING_DB_CONN");

        Assert.False(string.IsNullOrWhiteSpace(connectionString),
            "Set EQUIPMENT_BORROWING_DB_CONN before running this test.");
        Assert.Equal("equipbrrw_lab6test",
            new NpgsqlConnectionStringBuilder(connectionString).Database);

        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        var day = new DateTime(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc);
        var ada = new Student(0, "ST-100", "Ada", "ada@example.test");
        var camera = new Equipment(0, "EQ-001", "Camera", isAvailable: false);
        var projector = new Equipment(0, "EQ-003", "Projector");
        Borrowing cameraLoan;
        Borrowing projectorLoan;

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider
                .GetRequiredService<EquipmentBorrowingDbContext>();
            Assert.Equal("equipbrrw_lab6test", db.Database.GetDbConnection().Database);

            await using var transaction = await db.Database.BeginTransactionAsync();
            await db.Borrowings.ExecuteDeleteAsync();
            await db.Equipment.ExecuteDeleteAsync();
            await db.Students.ExecuteDeleteAsync();

            db.Students.AddRange(ada, new Student(0, "ST-400", "Dani"));
            db.Equipment.AddRange(camera, projector);
            await db.SaveChangesAsync();

            cameraLoan = new Borrowing(
                0, ada.Id, camera.Id, day.AddDays(-9), day.AddDays(-1));
            projectorLoan = new Borrowing(
                0, ada.Id, projector.Id, day.AddDays(-8), day.AddDays(2));
            projectorLoan.MarkAsReturned(day.AddDays(-2));

            db.Borrowings.AddRange(cameraLoan, projectorLoan);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        using var matching = await client.GetAsync("/api/v1/students?search=ST-100");
        Assert.Equal(HttpStatusCode.OK, matching.StatusCode);
        var matches = Assert.IsType<StudentResponse[]>(
            await matching.Content.ReadFromJsonAsync<StudentResponse[]>());
        var original = new StudentResponse(ada.Id, "ST-100", "Ada", "ada@example.test", true);
        Assert.Equal(original, Assert.Single(matches));

        using var noMatch = await client.GetAsync("/api/v1/students?search=no-match");
        Assert.Equal(HttpStatusCode.OK, noMatch.StatusCode);
        Assert.Empty(Assert.IsType<StudentResponse[]>(
            await noMatch.Content.ReadFromJsonAsync<StudentResponse[]>()));

        var studentUrl = $"/api/v1/students/{original.Id}";
        using var before = await client.GetAsync(studentUrl);
        Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        Assert.Equal(original, await before.Content.ReadFromJsonAsync<StudentResponse>());

        var request = new UpdateStudentRequest(
            "ST-100", "Ada Updated", "ada.updated@example.test");

        using var updated = await client.PutAsJsonAsync(studentUrl, request);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal(new StudentResponse(ada.Id, "ST-100",
                "Ada Updated", "ada.updated@example.test", true),
            await updated.Content.ReadFromJsonAsync<StudentResponse>());

        using var historyResponse = await client.GetAsync($"{studentUrl}/borrowings");
        Assert.Equal(HttpStatusCode.OK, historyResponse.StatusCode);
        var history = Assert.IsType<BorrowingResponse[]>(
            await historyResponse.Content.ReadFromJsonAsync<BorrowingResponse[]>());

        BorrowingResponse[] expectedHistory =
        [
            new(cameraLoan.Id, ada.Id, "ST-100", "Ada Updated", camera.Id,
                "EQ-001", "Camera", "2026-11-21", "2026-11-29", null, "Active"),
            new(projectorLoan.Id, ada.Id, "ST-100", "Ada Updated", projector.Id,
                "EQ-003", "Projector", "2026-11-22", "2026-12-02", "2026-11-28", "Returned")
        ];

        Assert.Equal(expectedHistory.OrderBy(loan => loan.Id).ToArray(),
            history.OrderBy(loan => loan.Id).ToArray());

        await using var readScope = factory.Services.CreateAsyncScope();
        var readDb = readScope.ServiceProvider
            .GetRequiredService<EquipmentBorrowingDbContext>();

        var saved = await readDb.Students.AsNoTracking()
            .SingleAsync(student => student.StudentNumber == "ST-100");
        Assert.Equal(ada.Id, saved.Id);
        Assert.Equal(request.FullName, saved.Name);
        Assert.Equal(request.Contact, saved.ContactInfo);
        Assert.True(saved.IsEligible);
        Assert.Equal(2, await readDb.Students.CountAsync());

        var savedLoans = await readDb.Borrowings.AsNoTracking()
            .OrderBy(loan => loan.Id).ToListAsync();
        var originalLoans = new[] { cameraLoan, projectorLoan };

        Assert.Equal(
            originalLoans.OrderBy(loan => loan.Id).Select(LoanState).ToArray(),
            savedLoans.Select(LoanState).ToArray());

        static (int Id, int StudentId, int EquipmentId, BorrowingStatus Status,
            DateTime Borrowed, DateTime Due, DateTime? Returned) LoanState(Borrowing loan) =>
            (loan.Id, loan.StudentId, loan.EquipmentId, loan.Status,
                loan.DateBorrowed, loan.ExpectedReturnDate, loan.ActualReturnDate);
    }
}
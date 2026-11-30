using System.Net;
using System.Net.Http.Json;
using EquipmentBorrowing.Api.DTOs;
using EquipmentBorrowing.Domain;
using EquipmentBorrowing.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace EquipmentBorrowing.Tests;

[CollectionDefinition("Lab 6 database", DisableParallelization = true)]
public class Lab6DatabaseCollection { }

[Collection("Lab 6 database")]
public class BorrowingTests
{
    [Fact]
    public async Task TC6_U03_SingleCheckoutCreatesActiveLoan()
    {
        var connectionString =
            Environment.GetEnvironmentVariable("EQUIPMENT_BORROWING_DB_CONN");

        Assert.False(string.IsNullOrWhiteSpace(connectionString),
            "Set EQUIPMENT_BORROWING_DB_CONN before running this test.");
        Assert.Equal("equipbrrw_lab6test",
            new NpgsqlConnectionStringBuilder(connectionString).Database);

        // D is November 30, 2026 in Manila.
        var checkoutTime = new DateTimeOffset(2026, 11, 30, 2, 0, 0, TimeSpan.Zero);
        var dueDate = checkoutTime.UtcDateTime.Date.AddDays(2);

        using var api = new WebApplicationFactory<Program>();
        using var factory = api.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(new FixedClock(checkoutTime));
            }));
        using var client = factory.CreateClient();

        await using (var seedScope = factory.Services.CreateAsyncScope())
        {
            var db = seedScope.ServiceProvider
                .GetRequiredService<EquipmentBorrowingDbContext>();
            Assert.Equal("equipbrrw_lab6test", db.Database.GetDbConnection().Database);

            await using var transaction = await db.Database.BeginTransactionAsync();
            await db.Borrowings.ExecuteDeleteAsync();
            await db.Equipment.ExecuteDeleteAsync();
            await db.Students.ExecuteDeleteAsync();
            db.Students.Add(new Student(0, "ST-400", "Dani"));
            db.Equipment.Add(new Equipment(0, "EQ-002", "Laptop"));
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        var students = await client.GetFromJsonAsync<StudentResponse[]>(
            "/api/v1/students?search=ST-400");
        var student = Assert.Single(students!, item => item.StudentNumber == "ST-400");

        var equipment = await client.GetFromJsonAsync<EquipmentResponse[]>(
            "/api/v1/equipment");
        var laptop = Assert.Single(equipment!, item => item.EquipmentCode == "EQ-002");
        Assert.True(laptop.IsAvailable);

        using var created = await client.PostAsJsonAsync(
            "/api/v1/borrowings",
            new BorrowSingleRequest(student.Id, laptop.Id, dueDate));

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var loan = Assert.IsType<BorrowingResponse>(
            await created.Content.ReadFromJsonAsync<BorrowingResponse>());
        Assert.True(loan.Id > 0);
        Assert.Equal(student.Id, loan.StudentId);
        Assert.Equal(laptop.Id, loan.EquipmentId);
        Assert.Equal("Active", loan.Status);
        Assert.Equal("2026-11-30", loan.BorrowedDate);
        Assert.Equal("2026-12-02", loan.ExpectedReturnDate);
        Assert.Null(loan.ReturnedDate);

        var location = Assert.IsType<Uri>(created.Headers.Location);
        using var retrieved = await client.GetAsync(location);
        Assert.Equal(HttpStatusCode.OK, retrieved.StatusCode);
        Assert.Equal(loan, await retrieved.Content.ReadFromJsonAsync<BorrowingResponse>());

        await using var readScope = factory.Services.CreateAsyncScope();
        var readDb = readScope.ServiceProvider
            .GetRequiredService<EquipmentBorrowingDbContext>();

        var saved = await readDb.Borrowings.AsNoTracking().SingleAsync();
        Assert.Equal(loan.Id, saved.Id);
        Assert.Equal(student.Id, saved.StudentId);
        Assert.Equal(laptop.Id, saved.EquipmentId);
        Assert.Equal(BorrowingStatus.Active, saved.Status);
        Assert.Equal(checkoutTime.UtcDateTime, saved.DateBorrowed);
        Assert.Equal(dueDate, saved.ExpectedReturnDate);

        var savedLaptop = await readDb.Equipment.AsNoTracking()
            .SingleAsync(item => item.Id == laptop.Id);
        Assert.False(savedLaptop.IsAvailable);
    }

    [Fact]
    public async Task TC6_U04_ActiveListReturnsOnlyActiveLoans()
    {
        var connectionString =
            Environment.GetEnvironmentVariable("EQUIPMENT_BORROWING_DB_CONN");

        Assert.False(string.IsNullOrWhiteSpace(connectionString),
            "Set EQUIPMENT_BORROWING_DB_CONN before running this test.");
        Assert.Equal("equipbrrw_lab6test",
            new NpgsqlConnectionStringBuilder(connectionString).Database);

        var day = new DateTime(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc);

        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        var ada = new Student(0, "ST-100", "Ada");
        var cara = new Student(0, "ST-300", "Cara");
        var camera = new Equipment(0, "EQ-001", "Camera", isAvailable: false);
        var projector = new Equipment(0, "EQ-003", "Projector");
        var tablet = new Equipment(0, "EQ-004", "Tablet", isAvailable: false);
        var microphone = new Equipment(0, "EQ-005", "Microphone", isAvailable: false);

        Borrowing cameraLoan;
        Borrowing projectorLoan;
        Borrowing tabletLoan;
        Borrowing microphoneLoan;

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider
                .GetRequiredService<EquipmentBorrowingDbContext>();
            Assert.Equal("equipbrrw_lab6test", db.Database.GetDbConnection().Database);

            await using var transaction = await db.Database.BeginTransactionAsync();
            await db.Borrowings.ExecuteDeleteAsync();
            await db.Equipment.ExecuteDeleteAsync();
            await db.Students.ExecuteDeleteAsync();

            db.Students.AddRange(ada, new Student(0, "ST-200", "Ben", isEligible: false),
                cara, new Student(0, "ST-400", "Dani"));
            db.Equipment.AddRange(camera, new Equipment(0, "EQ-002", "Laptop"),
                projector, tablet, microphone, new Equipment(0, "EQ-006", "Tripod"),
                new Equipment(0, "EQ-007", "Speaker"));
            await db.SaveChangesAsync();

            cameraLoan = new Borrowing(0, ada.Id, camera.Id, day.AddDays(-9), day.AddDays(-1));
            projectorLoan = new Borrowing(0, ada.Id, projector.Id, day.AddDays(-8), day.AddDays(2));
            tabletLoan = new Borrowing(0, cara.Id, tablet.Id, day.AddDays(-7), day.AddDays(2));
            microphoneLoan = new Borrowing(0, cara.Id, microphone.Id, day.AddDays(-7), day.AddDays(2));

            projectorLoan.MarkAsReturned(day.AddDays(-2));

            db.Borrowings.AddRange(cameraLoan, projectorLoan, tabletLoan, microphoneLoan);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        using var response = await client.GetAsync("/api/v1/borrowings?status=Active");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var loans = Assert.IsType<BorrowingResponse[]>(
            await response.Content.ReadFromJsonAsync<BorrowingResponse[]>());

        var expected = new[]
        {
        (cameraLoan.Id, ada.Id, ada.Name, camera.Id, camera.Identifier, camera.Name),
        (tabletLoan.Id, cara.Id, cara.Name, tablet.Id, tablet.Identifier, tablet.Name),
        (microphoneLoan.Id, cara.Id, cara.Name, microphone.Id, microphone.Identifier, microphone.Name)
    }.OrderBy(row => row.Item1).ToArray();

        var actual = loans.OrderBy(loan => loan.Id)
            .Select(loan => (loan.Id, loan.StudentId, loan.FullName,
                loan.EquipmentId, loan.EquipmentCode, loan.EquipmentName))
            .ToArray();

        Assert.Equal(expected, actual);
        Assert.All(loans, loan => Assert.Equal("Active", loan.Status));
        Assert.DoesNotContain(loans, loan => loan.Id == projectorLoan.Id);

        await using var readScope = factory.Services.CreateAsyncScope();
        var readDb = readScope.ServiceProvider
            .GetRequiredService<EquipmentBorrowingDbContext>();

        var saved = await readDb.Borrowings.AsNoTracking().ToListAsync();
        var seeded = new[] { cameraLoan, projectorLoan, tabletLoan, microphoneLoan };

        Assert.Equal(
            seeded.OrderBy(loan => loan.Id).Select(loan => (loan.Id, loan.Status)).ToArray(),
            saved.OrderBy(loan => loan.Id).Select(loan => (loan.Id, loan.Status)).ToArray());
    }

    [Fact]
    public async Task TC6_U05_ReturnPreservesHistoryAndRejectsRepeat()
    {
        var connectionString =
            Environment.GetEnvironmentVariable("EQUIPMENT_BORROWING_DB_CONN");

        Assert.False(string.IsNullOrWhiteSpace(connectionString),
            "Set EQUIPMENT_BORROWING_DB_CONN before running this test.");
        Assert.Equal("equipbrrw_lab6test",
            new NpgsqlConnectionStringBuilder(connectionString).Database);

        var returnTime = new DateTimeOffset(2026, 11, 30, 2, 0, 0, TimeSpan.Zero);
        var day = returnTime.UtcDateTime.Date;

        using var api = new WebApplicationFactory<Program>();
        using var factory = api.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(new FixedClock(returnTime));
            }));
        using var client = factory.CreateClient();

        var ada = new Student(0, "ST-100", "Ada");
        var camera = new Equipment(0, "EQ-001", "Camera", isAvailable: false);
        Borrowing original;

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EquipmentBorrowingDbContext>();
            Assert.Equal("equipbrrw_lab6test", db.Database.GetDbConnection().Database);

            await using var transaction = await db.Database.BeginTransactionAsync();
            await db.Borrowings.ExecuteDeleteAsync();
            await db.Equipment.ExecuteDeleteAsync();
            await db.Students.ExecuteDeleteAsync();

            db.Students.Add(ada);
            db.Equipment.Add(camera);
            await db.SaveChangesAsync();

            original = new Borrowing(0, ada.Id, camera.Id, day.AddDays(-9), day.AddDays(-1));
            db.Borrowings.Add(original);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        var loanUrl = $"/api/v1/borrowings/{original.Id}";
        using var returned = await client.PostAsync($"{loanUrl}/return", null);
        Assert.Equal(HttpStatusCode.OK, returned.StatusCode);

        var loan = Assert.IsType<BorrowingResponse>(
            await returned.Content.ReadFromJsonAsync<BorrowingResponse>());
        Assert.Equal(original.Id, loan.Id);
        Assert.Equal(ada.Id, loan.StudentId);
        Assert.Equal(camera.Id, loan.EquipmentId);
        Assert.Equal("Returned", loan.Status);
        Assert.Equal("2026-11-30", loan.ReturnedDate);

        using var history = await client.GetAsync(loanUrl);
        Assert.Equal(HttpStatusCode.OK, history.StatusCode);
        Assert.Equal(loan, await history.Content.ReadFromJsonAsync<BorrowingResponse>());

        using var repeated = await client.PostAsync($"{loanUrl}/return", null);
        Assert.Equal(HttpStatusCode.Conflict, repeated.StatusCode);

        await using var readScope = factory.Services.CreateAsyncScope();
        var readDb = readScope.ServiceProvider.GetRequiredService<EquipmentBorrowingDbContext>();

        var saved = await readDb.Borrowings.AsNoTracking().SingleAsync();
        Assert.Equal(original.Id, saved.Id);
        Assert.Equal(ada.Id, saved.StudentId);
        Assert.Equal(camera.Id, saved.EquipmentId);
        Assert.Equal(original.DateBorrowed, saved.DateBorrowed);
        Assert.Equal(original.ExpectedReturnDate, saved.ExpectedReturnDate);
        Assert.Equal(BorrowingStatus.Returned, saved.Status);
        Assert.Equal(returnTime.UtcDateTime, saved.ActualReturnDate);

        var savedCamera = await readDb.Equipment.AsNoTracking()
            .SingleAsync(item => item.Id == camera.Id);
        Assert.True(savedCamera.IsAvailable);
    }

    [Fact]
    public async Task TC6_U06_BatchCheckoutSavesBothLoans()
    {
        var connectionString =
            Environment.GetEnvironmentVariable("EQUIPMENT_BORROWING_DB_CONN");

        Assert.False(string.IsNullOrWhiteSpace(connectionString),
            "Set EQUIPMENT_BORROWING_DB_CONN before running this test.");
        Assert.Equal("equipbrrw_lab6test",
            new NpgsqlConnectionStringBuilder(connectionString).Database);

        var checkoutTime = new DateTimeOffset(2026, 11, 30, 2, 0, 0, TimeSpan.Zero);
        var dueDate = checkoutTime.UtcDateTime.Date.AddDays(2);

        using var api = new WebApplicationFactory<Program>();
        using var factory = api.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(new FixedClock(checkoutTime));
            }));
        using var client = factory.CreateClient();

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EquipmentBorrowingDbContext>();
            Assert.Equal("equipbrrw_lab6test", db.Database.GetDbConnection().Database);

            await using var transaction = await db.Database.BeginTransactionAsync();
            await db.Borrowings.ExecuteDeleteAsync();
            await db.Equipment.ExecuteDeleteAsync();
            await db.Students.ExecuteDeleteAsync();

            db.Students.Add(new Student(0, "ST-400", "Dani"));
            db.Equipment.AddRange(
                new Equipment(0, "EQ-002", "Laptop"),
                new Equipment(0, "EQ-006", "Tripod"));

            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        var students = await client.GetFromJsonAsync<StudentResponse[]>(
            "/api/v1/students?search=ST-400");
        var dani = Assert.Single(students!, student => student.StudentNumber == "ST-400");

        var items = await client.GetFromJsonAsync<EquipmentResponse[]>("/api/v1/equipment");
        var laptop = Assert.Single(items!, item => item.EquipmentCode == "EQ-002");
        var tripod = Assert.Single(items!, item => item.EquipmentCode == "EQ-006");
        Assert.True(laptop.IsAvailable);
        Assert.True(tripod.IsAvailable);

        using var response = await client.PostAsJsonAsync(
            "/api/v1/checkout-requests",
            new CheckoutBatchRequest(dani.Id, [laptop.Id, tripod.Id], dueDate));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var batch = Assert.IsType<CheckoutBatchResponse>(
            await response.Content.ReadFromJsonAsync<CheckoutBatchResponse>());

        var expectedItemIds = new[] { laptop.Id, tripod.Id }.OrderBy(id => id).ToArray();
        Assert.Equal(expectedItemIds,
            batch.Borrowings.Select(loan => loan.EquipmentId).OrderBy(id => id).ToArray());
        Assert.Equal(2, batch.Borrowings.Select(loan => loan.Id).Distinct().Count());
        Assert.All(batch.Borrowings, loan =>
        {
            Assert.True(loan.Id > 0);
            Assert.Equal(dani.Id, loan.StudentId);
            Assert.Equal("Active", loan.Status);
            Assert.Equal("2026-12-02", loan.ExpectedReturnDate);
        });

        await using var readScope = factory.Services.CreateAsyncScope();
        var readDb = readScope.ServiceProvider.GetRequiredService<EquipmentBorrowingDbContext>();

        var savedLoans = await readDb.Borrowings.AsNoTracking()
            .OrderBy(loan => loan.Id).ToListAsync();

        Assert.Equal(
            batch.Borrowings.OrderBy(loan => loan.Id)
                .Select(loan => (loan.Id, loan.StudentId, loan.EquipmentId)).ToArray(),
            savedLoans.Select(loan => (loan.Id, loan.StudentId, loan.EquipmentId)).ToArray());

        Assert.All(savedLoans, loan =>
        {
            Assert.Equal(BorrowingStatus.Active, loan.Status);
            Assert.Equal(dueDate, loan.ExpectedReturnDate);
        });

        var savedItems = await readDb.Equipment.AsNoTracking()
            .OrderBy(item => item.Id).ToListAsync();

        Assert.Equal(expectedItemIds, savedItems.Select(item => item.Id).ToArray());
        Assert.All(savedItems, item => Assert.False(item.IsAvailable));
    }

    [Fact]
    public async Task TC6_U07_StudentHistoryDistinguishesPopulatedEmptyAndMissing()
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
        var ada = new Student(0, "ST-100", "Ada");
        var cara = new Student(0, "ST-300", "Cara");
        var dani = new Student(0, "ST-400", "Dani");
        var camera = new Equipment(0, "EQ-001", "Camera", isAvailable: false);
        var projector = new Equipment(0, "EQ-003", "Projector");
        var tablet = new Equipment(0, "EQ-004", "Tablet", isAvailable: false);
        Borrowing cameraLoan;
        Borrowing projectorLoan;
        Borrowing tabletLoan;

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EquipmentBorrowingDbContext>();
            Assert.Equal("equipbrrw_lab6test", db.Database.GetDbConnection().Database);

            await using var transaction = await db.Database.BeginTransactionAsync();
            await db.Borrowings.ExecuteDeleteAsync();
            await db.Equipment.ExecuteDeleteAsync();
            await db.Students.ExecuteDeleteAsync();

            db.Students.AddRange(ada, cara, dani);
            db.Equipment.AddRange(camera, projector, tablet);
            await db.SaveChangesAsync();

            cameraLoan = new Borrowing(0, ada.Id, camera.Id, day.AddDays(-9), day.AddDays(-1));
            projectorLoan = new Borrowing(0, ada.Id, projector.Id, day.AddDays(-8), day.AddDays(2));
            projectorLoan.MarkAsReturned(day.AddDays(-2));
            tabletLoan = new Borrowing(0, cara.Id, tablet.Id, day.AddDays(-7), day.AddDays(2));

            db.Borrowings.AddRange(cameraLoan, projectorLoan, tabletLoan);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        using var studentResponse = await client.GetAsync($"/api/v1/students/{ada.Id}");
        Assert.Equal(HttpStatusCode.OK, studentResponse.StatusCode);
        var adaFromApi = Assert.IsType<StudentResponse>(
            await studentResponse.Content.ReadFromJsonAsync<StudentResponse>());
        Assert.Equal(ada.Id, adaFromApi.Id);
        Assert.Equal("ST-100", adaFromApi.StudentNumber);

        using var adaHistory = await client.GetAsync(
            $"/api/v1/students/{adaFromApi.Id}/borrowings");
        Assert.Equal(HttpStatusCode.OK, adaHistory.StatusCode);

        var actual = Assert.IsType<BorrowingResponse[]>(
            await adaHistory.Content.ReadFromJsonAsync<BorrowingResponse[]>());
        BorrowingResponse[] expected =
        [
            new(cameraLoan.Id, ada.Id, "ST-100", "Ada", camera.Id, "EQ-001",
            "Camera", "2026-11-21", "2026-11-29", null, "Active"),
        new(projectorLoan.Id, ada.Id, "ST-100", "Ada", projector.Id, "EQ-003",
            "Projector", "2026-11-22", "2026-12-02", "2026-11-28", "Returned")
        ];
        Assert.Equal(expected.OrderBy(loan => loan.Id).ToArray(),
            actual.OrderBy(loan => loan.Id).ToArray());

        using var daniHistory = await client.GetAsync($"/api/v1/students/{dani.Id}/borrowings");
        Assert.Equal(HttpStatusCode.OK, daniHistory.StatusCode);
        Assert.Empty(Assert.IsType<BorrowingResponse[]>(
            await daniHistory.Content.ReadFromJsonAsync<BorrowingResponse[]>()));

        using var missing = await client.GetAsync("/api/v1/students/0/borrowings");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);

        await using var readScope = factory.Services.CreateAsyncScope();
        var readDb = readScope.ServiceProvider.GetRequiredService<EquipmentBorrowingDbContext>();
        var saved = await readDb.Borrowings.AsNoTracking().ToListAsync();

        var seeded = new[] { cameraLoan, projectorLoan, tabletLoan };
        Assert.Equal(
            seeded.OrderBy(loan => loan.Id)
                .Select(loan => (loan.Id, loan.StudentId, loan.EquipmentId, loan.Status)).ToArray(),
            saved.OrderBy(loan => loan.Id)
                .Select(loan => (loan.Id, loan.StudentId, loan.EquipmentId, loan.Status)).ToArray());
    }

    [Fact]
    public async Task TC6_U08_EquipmentHistoryDistinguishesPopulatedEmptyAndMissing()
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
        var ada = new Student(0, "ST-100", "Ada");
        var cara = new Student(0, "ST-300", "Cara");
        var camera = new Equipment(0, "EQ-001", "Camera", isAvailable: false);
        var laptop = new Equipment(0, "EQ-002", "Laptop");
        var projector = new Equipment(0, "EQ-003", "Projector");
        var tablet = new Equipment(0, "EQ-004", "Tablet", isAvailable: false);

        Borrowing cameraLoan;
        Borrowing projectorLoan;
        Borrowing tabletLoan;

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EquipmentBorrowingDbContext>();
            Assert.Equal("equipbrrw_lab6test", db.Database.GetDbConnection().Database);

            await using var transaction = await db.Database.BeginTransactionAsync();
            await db.Borrowings.ExecuteDeleteAsync();
            await db.Equipment.ExecuteDeleteAsync();
            await db.Students.ExecuteDeleteAsync();

            db.Students.AddRange(ada, cara);
            db.Equipment.AddRange(camera, laptop, projector, tablet);
            await db.SaveChangesAsync();

            cameraLoan = new Borrowing(
                0, ada.Id, camera.Id, day.AddDays(-9), day.AddDays(-1));
            projectorLoan = new Borrowing(
                0, ada.Id, projector.Id, day.AddDays(-8), day.AddDays(2));
            projectorLoan.MarkAsReturned(day.AddDays(-2));
            tabletLoan = new Borrowing(
                0, cara.Id, tablet.Id, day.AddDays(-7), day.AddDays(2));

            db.Borrowings.AddRange(cameraLoan, projectorLoan, tabletLoan);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        using var cameraResponse = await client.GetAsync($"/api/v1/equipment/{camera.Id}");
        Assert.Equal(HttpStatusCode.OK, cameraResponse.StatusCode);

        var cameraFromApi = Assert.IsType<EquipmentResponse>(
            await cameraResponse.Content.ReadFromJsonAsync<EquipmentResponse>());
        Assert.Equal(camera.Id, cameraFromApi.Id);
        Assert.Equal("EQ-001", cameraFromApi.EquipmentCode);

        using var cameraHistory = await client.GetAsync(
            $"/api/v1/equipment/{cameraFromApi.Id}/borrowings");
        Assert.Equal(HttpStatusCode.OK, cameraHistory.StatusCode);

        var history = Assert.IsType<BorrowingResponse[]>(
            await cameraHistory.Content.ReadFromJsonAsync<BorrowingResponse[]>());

        Assert.Equal(
            new BorrowingResponse(cameraLoan.Id, ada.Id, "ST-100", "Ada",
                camera.Id, "EQ-001", "Camera", "2026-11-21", "2026-11-29",
                null, "Active"),
            Assert.Single(history));

        using var emptyHistory = await client.GetAsync(
            $"/api/v1/equipment/{laptop.Id}/borrowings");
        Assert.Equal(HttpStatusCode.OK, emptyHistory.StatusCode);
        Assert.Empty(Assert.IsType<BorrowingResponse[]>(
            await emptyHistory.Content.ReadFromJsonAsync<BorrowingResponse[]>()));

        using var missing = await client.GetAsync("/api/v1/equipment/0/borrowings");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);

        await using var readScope = factory.Services.CreateAsyncScope();
        var readDb = readScope.ServiceProvider.GetRequiredService<EquipmentBorrowingDbContext>();
        var saved = await readDb.Borrowings.AsNoTracking()
            .OrderBy(loan => loan.Id)
            .ToListAsync();

        var seeded = new[] { cameraLoan, projectorLoan, tabletLoan };
        Assert.Equal(
            seeded.OrderBy(loan => loan.Id)
                .Select(loan => (loan.Id, loan.StudentId, loan.EquipmentId, loan.Status))
                .ToArray(),
            saved.Select(loan => (loan.Id, loan.StudentId, loan.EquipmentId, loan.Status))
                .ToArray());
    }

    [Fact]
    public async Task TC6_U09_SearchFilterAndSortBorrowings()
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
        var ada = new Student(0, "ST-100", "Ada");
        var cara = new Student(0, "ST-300", "Cara");
        var camera = new Equipment(0, "EQ-001", "Camera", isAvailable: false);
        var projector = new Equipment(0, "EQ-003", "Projector");
        var tablet = new Equipment(0, "EQ-004", "Tablet", isAvailable: false);
        var microphone = new Equipment(0, "EQ-005", "Microphone", isAvailable: false);

        Borrowing cameraLoan;
        Borrowing projectorLoan;
        Borrowing tabletLoan;
        Borrowing microphoneLoan;

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EquipmentBorrowingDbContext>();
            Assert.Equal("equipbrrw_lab6test", db.Database.GetDbConnection().Database);

            await using var transaction = await db.Database.BeginTransactionAsync();
            await db.Borrowings.ExecuteDeleteAsync();
            await db.Equipment.ExecuteDeleteAsync();
            await db.Students.ExecuteDeleteAsync();

            db.Students.AddRange(ada, cara);
            db.Equipment.AddRange(camera, projector, tablet, microphone);
            await db.SaveChangesAsync();

            cameraLoan = new Borrowing(
                0, ada.Id, camera.Id, day.AddDays(-9), day.AddDays(-1));
            projectorLoan = new Borrowing(
                0, ada.Id, projector.Id, day.AddDays(-8), day.AddDays(2));
            projectorLoan.MarkAsReturned(day.AddDays(-2));
            tabletLoan = new Borrowing(
                0, cara.Id, tablet.Id, day.AddDays(-7), day.AddDays(2));
            microphoneLoan = new Borrowing(
                0, cara.Id, microphone.Id, day.AddDays(-7), day.AddDays(2));

            db.Borrowings.AddRange(cameraLoan, projectorLoan, tabletLoan, microphoneLoan);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        var checkoutTie = new[] { tabletLoan.Id, microphoneLoan.Id }
            .OrderBy(id => id).ToArray();

        var dueTie = new[] { projectorLoan.Id, tabletLoan.Id, microphoneLoan.Id }
            .OrderBy(id => id).ToArray();

        int[] checkoutAscending = [cameraLoan.Id, projectorLoan.Id, .. checkoutTie];
        int[] dueAscending = [cameraLoan.Id, .. dueTie];

        // Search by student name, student number, equipment name, and equipment code.
        await AssertQueryAsync("?search=dA", cameraLoan.Id, projectorLoan.Id);
        await AssertQueryAsync("?search=t-100", cameraLoan.Id, projectorLoan.Id);
        await AssertQueryAsync("?search=mEr", cameraLoan.Id);
        await AssertQueryAsync("?search=q-005", microphoneLoan.Id);
        await AssertQueryAsync("?search=no-match");

        await AssertQueryAsync("?status=Active", [cameraLoan.Id, .. checkoutTie]);
        await AssertQueryAsync("?status=Returned", projectorLoan.Id);
        await AssertQueryAsync("?status=All", checkoutAscending);

        await AssertQueryAsync("?sort=borrowedDate&direction=asc", checkoutAscending);
        await AssertQueryAsync("?sort=borrowedDate&direction=desc",
            checkoutAscending.Reverse().ToArray());
        await AssertQueryAsync("?sort=expectedReturnDate&direction=asc", dueAscending);
        await AssertQueryAsync("?sort=expectedReturnDate&direction=desc",
            dueAscending.Reverse().ToArray());

        await AssertQueryAsync(
            "?search=cAr&status=Active&sort=expectedReturnDate&direction=desc",
            checkoutTie.Reverse().ToArray());

        // Clearing the query criteria restores the full list.
        await AssertQueryAsync("", checkoutAscending);

        await using var readScope = factory.Services.CreateAsyncScope();
        var readDb = readScope.ServiceProvider.GetRequiredService<EquipmentBorrowingDbContext>();
        var saved = await readDb.Borrowings.AsNoTracking()
            .OrderBy(loan => loan.Id)
            .ToListAsync();

        var seeded = new[] { cameraLoan, projectorLoan, tabletLoan, microphoneLoan };
        Assert.Equal(
            seeded.OrderBy(loan => loan.Id).Select(LoanState).ToArray(),
            saved.Select(LoanState).ToArray());

        async Task AssertQueryAsync(string query, params int[] expectedIds)
        {
            using var response = await client.GetAsync($"/api/v1/borrowings{query}");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            var loans = Assert.IsType<BorrowingResponse[]>(
                await response.Content.ReadFromJsonAsync<BorrowingResponse[]>());

            Assert.Equal(expectedIds, loans.Select(loan => loan.Id).ToArray());
        }

        static (int Id, int StudentId, int EquipmentId, BorrowingStatus Status,
            DateTime Borrowed, DateTime Due, DateTime? Returned) LoanState(Borrowing loan) =>
            (loan.Id, loan.StudentId, loan.EquipmentId, loan.Status,
                loan.DateBorrowed, loan.ExpectedReturnDate, loan.ActualReturnDate);
    }

    [Fact]
    public async Task TC6_U14_RestrictionBlocksCheckoutAndAllowsReturn()
    {
        var connectionString =
            Environment.GetEnvironmentVariable("EQUIPMENT_BORROWING_DB_CONN");

        Assert.False(string.IsNullOrWhiteSpace(connectionString),
            "Set EQUIPMENT_BORROWING_DB_CONN before running this test.");
        Assert.Equal("equipbrrw_lab6test",
            new NpgsqlConnectionStringBuilder(connectionString).Database);

        var now = new DateTimeOffset(2026, 11, 30, 2, 0, 0, TimeSpan.Zero);
        var day = now.UtcDateTime.Date;

        using var api = new WebApplicationFactory<Program>();
        using var factory = api.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(new FixedClock(now));
            }));
        using var client = factory.CreateClient();

        var ada = new Student(0, "ST-100", "Ada");
        var camera = new Equipment(0, "EQ-001", "Camera", isAvailable: false);
        var laptop = new Equipment(0, "EQ-002", "Laptop");
        Borrowing cameraLoan;

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EquipmentBorrowingDbContext>();
            Assert.Equal("equipbrrw_lab6test", db.Database.GetDbConnection().Database);

            await using var transaction = await db.Database.BeginTransactionAsync();
            await db.Borrowings.ExecuteDeleteAsync();
            await db.Equipment.ExecuteDeleteAsync();
            await db.Students.ExecuteDeleteAsync();

            db.Students.Add(ada);
            db.Equipment.AddRange(camera, laptop);
            await db.SaveChangesAsync();

            cameraLoan = new Borrowing(
                0, ada.Id, camera.Id, day.AddDays(-9), day.AddDays(-1));
            db.Borrowings.Add(cameraLoan);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        var eligibilityUrl = $"/api/v1/students/{ada.Id}/eligibility";
        var checkout = new BorrowSingleRequest(ada.Id, laptop.Id, day.AddDays(2));

        using var restricted = await client.PatchAsJsonAsync(
            eligibilityUrl, new UpdateEligibilityRequest(false));
        Assert.Equal(HttpStatusCode.OK, restricted.StatusCode);
        Assert.False(Assert.IsType<StudentResponse>(
            await restricted.Content.ReadFromJsonAsync<StudentResponse>()).IsEligible);

        using var rejected = await client.PostAsJsonAsync("/api/v1/borrowings", checkout);
        Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);
        var error = Assert.IsType<ErrorResponse>(
            await rejected.Content.ReadFromJsonAsync<ErrorResponse>());
        Assert.Equal("STUDENT_INELIGIBLE", error.Code);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EquipmentBorrowingDbContext>();
            Assert.False((await db.Students.AsNoTracking().SingleAsync()).IsEligible);

            var existing = await db.Borrowings.AsNoTracking().SingleAsync();
            Assert.Equal(cameraLoan.Id, existing.Id);
            Assert.Equal(BorrowingStatus.Active, existing.Status);

            var availableLaptop = await db.Equipment.AsNoTracking()
                .SingleAsync(item => item.Id == laptop.Id);
            Assert.True(availableLaptop.IsAvailable);
        }

        using var returned = await client.PostAsync(
            $"/api/v1/borrowings/{cameraLoan.Id}/return", null);
        Assert.Equal(HttpStatusCode.OK, returned.StatusCode);
        var returnedLoan = Assert.IsType<BorrowingResponse>(
            await returned.Content.ReadFromJsonAsync<BorrowingResponse>());
        Assert.Equal(cameraLoan.Id, returnedLoan.Id);
        Assert.Equal("Returned", returnedLoan.Status);

        using var permitted = await client.PatchAsJsonAsync(
            eligibilityUrl, new UpdateEligibilityRequest(true));
        Assert.Equal(HttpStatusCode.OK, permitted.StatusCode);
        Assert.True(Assert.IsType<StudentResponse>(
            await permitted.Content.ReadFromJsonAsync<StudentResponse>()).IsEligible);

        using var created = await client.PostAsJsonAsync("/api/v1/borrowings", checkout);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var laptopLoan = Assert.IsType<BorrowingResponse>(
            await created.Content.ReadFromJsonAsync<BorrowingResponse>());
        Assert.Equal(ada.Id, laptopLoan.StudentId);
        Assert.Equal(laptop.Id, laptopLoan.EquipmentId);
        Assert.Equal("Active", laptopLoan.Status);

        await using var readScope = factory.Services.CreateAsyncScope();
        var readDb = readScope.ServiceProvider
            .GetRequiredService<EquipmentBorrowingDbContext>();
        Assert.True((await readDb.Students.AsNoTracking().SingleAsync()).IsEligible);

        var loans = await readDb.Borrowings.AsNoTracking().ToListAsync();
        Assert.Equal(2, loans.Count);

        var savedCameraLoan = Assert.Single(loans, loan => loan.Id == cameraLoan.Id);
        Assert.Equal(ada.Id, savedCameraLoan.StudentId);
        Assert.Equal(camera.Id, savedCameraLoan.EquipmentId);
        Assert.Equal(BorrowingStatus.Returned, savedCameraLoan.Status);
        Assert.Equal(now.UtcDateTime, savedCameraLoan.ActualReturnDate);

        var savedLaptopLoan = Assert.Single(loans, loan => loan.Id == laptopLoan.Id);
        Assert.Equal(ada.Id, savedLaptopLoan.StudentId);
        Assert.Equal(laptop.Id, savedLaptopLoan.EquipmentId);
        Assert.Equal(BorrowingStatus.Active, savedLaptopLoan.Status);

        var items = await readDb.Equipment.AsNoTracking().ToListAsync();
        Assert.True(Assert.Single(items, item => item.Id == camera.Id).IsAvailable);
        Assert.False(Assert.Single(items, item => item.Id == laptop.Id).IsAvailable);
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone =>
            TimeZoneInfo.FindSystemTimeZoneById("Asia/Manila");

        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
using System.Net;
using System.Net.Http.Json;
using EquipmentBorrowing.Api.DTOs;
using EquipmentBorrowing.Desktop.Services;
using EquipmentBorrowing.Domain;
using EquipmentBorrowing.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace EquipmentBorrowing.Tests;

[Collection("Lab 6 database")]
public class EquipmentAndRegressionTests
{
    private static readonly DateTime Day = new(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc);
    private const string EquipmentUrl = "/api/v1/equipment";
    private const string StudentsUrl = "/api/v1/students";
    private const string LoansUrl = "/api/v1/borrowings";
    private const string BatchUrl = "/api/v1/checkout-requests";

    [Fact]
    public async Task TC6_U15_RegisterEquipmentPersistsOneAvailableItem()
    {
        using var fixture = await Fixture.CreateAsync();
        var item = await fixture.CreateEquipmentAsync();
        using var duplicate = await fixture.Client.PostAsJsonAsync(EquipmentUrl,
            new CreateEquipmentRequest("EQ-001", "Duplicate", null));
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EquipmentBorrowingDbContext>();
        var saved = await db.Equipment.AsNoTracking().SingleAsync(row => row.Id == item.Id);
        Assert.Equal(item, new EquipmentResponse(saved.Id, saved.Identifier,
            saved.Name, saved.Description, saved.IsAvailable));
        Assert.Equal(8, await db.Equipment.CountAsync());
    }

    [Fact]
    public async Task TC6_U16_EditEquipmentPreservesAvailabilityAndHistory()
    {
        using var fixture = await Fixture.CreateAsync();
        var camera = fixture.Items[0];
        var original = await fixture.GetAsync<BorrowingResponse[]>($"{EquipmentUrl}/{camera.Id}/borrowings");
        Assert.Equal("Active", Assert.Single(original).Status);

        var url = $"{EquipmentUrl}/{camera.Id}";
        using var response = await fixture.Client.PutAsJsonAsync(url,
            new UpdateEquipmentRequest("EQ-001", "Camera Updated", "Updated description"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var expected = new EquipmentResponse(camera.Id, "EQ-001",
            "Camera Updated", "Updated description", false);
        Assert.Equal(expected, await response.Content.ReadFromJsonAsync<EquipmentResponse>());
        Assert.Equal(expected, await fixture.GetAsync<EquipmentResponse>(url));
        var history = await fixture.GetAsync<BorrowingResponse[]>($"{url}/borrowings");
        Assert.Equal(Assert.Single(original) with { EquipmentName = expected.Name }, Assert.Single(history));

        var state = await fixture.ReadStateAsync();
        Assert.Contains((camera.Id, expected.EquipmentCode, expected.Name,
            expected.Description, false), state.Equipment);
        var loan = Assert.Single(state.Loans, row => row.EquipmentId == camera.Id);
        Assert.Equal(Assert.Single(original).Id, loan.Id);
        Assert.Equal(fixture.Students[0].Id, loan.StudentId);
        Assert.Equal(BorrowingStatus.Active, loan.Status);
    }

    [Fact]
    public async Task TC6_E01_NormalizedDuplicatesAreRejected()
    {
        using var fixture = await Fixture.CreateAsync();
        var before = await fixture.ReadStateAsync();
        using var studentCreate = await fixture.Client.PostAsJsonAsync(StudentsUrl,
            new CreateStudentRequest(" st-100 ", "Duplicate", null));
        using var studentEdit = await fixture.Client.PutAsJsonAsync($"{StudentsUrl}/{fixture.Students[3].Id}",
            new UpdateStudentRequest(" ST-100 ", "Duplicate", null));
        using var equipmentCreate = await fixture.Client.PostAsJsonAsync(EquipmentUrl,
            new CreateEquipmentRequest(" eq-001 ", "Duplicate", null));
        using var equipmentEdit = await fixture.Client.PutAsJsonAsync($"{EquipmentUrl}/{fixture.Items[1].Id}",
            new UpdateEquipmentRequest(" EQ-001 ", "Duplicate", null));
        Assert.All(new[] { studentCreate, studentEdit, equipmentCreate, equipmentEdit },
            response => Assert.Equal(HttpStatusCode.Conflict, response.StatusCode));

        await fixture.AssertUniqueViolationAsync(db => db.Students.Add(new Student(0, "ST-100", "Duplicate")));
        await fixture.AssertUniqueViolationAsync(db => db.Equipment.Add(new Equipment(0, "EQ-001", "Duplicate")));
        await fixture.AssertStateAsync(before);
    }

    [Theory]
    [InlineData(2, false, true)]
    [InlineData(0, true, true)]
    [InlineData(2, true, false)]
    public async Task TC6_E02_CheckoutEnforcesExactLoanLimit(int studentIndex, bool batch, bool succeeds)
    {
        using var fixture = await Fixture.CreateAsync();
        var student = fixture.Students[studentIndex];
        var laptop = fixture.Items[1];
        var tripod = fixture.Items[5];
        var before = await fixture.ReadStateAsync();

        using var response = batch
            ? await fixture.Client.PostAsJsonAsync(BatchUrl,
                new CheckoutBatchRequest(student.Id, [laptop.Id, tripod.Id], Day.AddDays(2)))
            : await fixture.Client.PostAsJsonAsync(LoansUrl,
                new BorrowSingleRequest(student.Id, laptop.Id, Day.AddDays(2)));
        Assert.Equal(succeeds ? HttpStatusCode.Created : HttpStatusCode.Conflict, response.StatusCode);

        if (!succeeds)
        {
            await fixture.AssertStateAsync(before);
            return;
        }

        var after = await fixture.ReadStateAsync();
        Assert.Equal(3, after.Loans.Count(loan => loan.StudentId == student.Id &&
            loan.Status == BorrowingStatus.Active));
        Assert.Equal(before.Loans.Length + (batch ? 2 : 1), after.Loans.Length);
        Assert.False(Assert.Single(after.Equipment, row => row.Id == laptop.Id).IsAvailable);
        Assert.Equal(!batch, Assert.Single(after.Equipment, row => row.Id == tripod.Id).IsAvailable);
    }

    [Fact]
    public async Task TC6_E03_ProtocolErrorsLeaveDatabaseUnchanged()
    {
        using var fixture = await Fixture.CreateAsync();
        var before = await fixture.ReadStateAsync();
        using var badJson = new StringContent("{", System.Text.Encoding.UTF8, "application/json");
        using var malformed = await fixture.Client.PostAsync(StudentsUrl, badJson);
        using var invalidStudent = await fixture.Client.PostAsJsonAsync(StudentsUrl,
            new CreateStudentRequest("", "Invalid", null));
        using var invalidEquipment = await fixture.Client.PostAsJsonAsync(EquipmentUrl,
            new CreateEquipmentRequest("", "Invalid", null));
        using var badDate = await fixture.Client.PostAsJsonAsync(LoansUrl,
            new BorrowSingleRequest(fixture.Students[3].Id, fixture.Items[1].Id, Day));
        using var badBatch = await fixture.Client.PostAsJsonAsync(BatchUrl,
            new CheckoutBatchRequest(fixture.Students[3].Id, [fixture.Items[1].Id], Day.AddDays(2)));
        using var badStatus = await fixture.Client.GetAsync($"{LoansUrl}?status=invalid");
        Assert.All(new[] { malformed, invalidStudent, invalidEquipment, badDate, badBatch, badStatus },
            response => Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode));

        using var missing = await fixture.Client.GetAsync($"{EquipmentUrl}/0");
        using var route = await fixture.Client.GetAsync("/api/v1/no-such-route");
        using var method = await fixture.Client.DeleteAsync(EquipmentUrl);
        using var conflict = await fixture.Client.PostAsJsonAsync(LoansUrl,
            new BorrowSingleRequest(fixture.Students[1].Id, fixture.Items[1].Id, Day.AddDays(2)));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, route.StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, method.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        Assert.Equal("STUDENT_INELIGIBLE",
            (await conflict.Content.ReadFromJsonAsync<ErrorResponse>())?.Code);
        await fixture.AssertStateAsync(before);
    }

    [Fact]
    public async Task TC6_E04_InjectedFailureRollsBackCheckout()
    {
        var probe = new CheckoutWriteProbe();
        using var fixture = await Fixture.CreateAsync(probe);
        var before = await fixture.ReadStateAsync();
        probe.Arm = true;
        using var response = await fixture.Client.PostAsJsonAsync($"{BatchUrl}?simulateFailure=true",
            new CheckoutBatchRequest(fixture.Students[3].Id,
                [fixture.Items[1].Id, fixture.Items[5].Id], Day.AddDays(2)));
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("INTERNAL_SERVER_ERROR",
            (await response.Content.ReadFromJsonAsync<ErrorResponse>())?.Code);
        Assert.Equal(2, probe.RowsSaved);
        await fixture.AssertStateAsync(before);
    }

    [Fact]
    public async Task TC6_E05_StaleCheckoutAndDuplicateActiveRowsAreRejected()
    {
        using var fixture = await Fixture.CreateAsync();
        var laptop = fixture.Items[1];
        Assert.True((await fixture.GetAsync<EquipmentResponse>($"{EquipmentUrl}/{laptop.Id}")).IsAvailable);
        using var issued = await fixture.Client.PostAsJsonAsync(LoansUrl,
            new BorrowSingleRequest(fixture.Students[3].Id, laptop.Id, Day.AddDays(2)));
        Assert.Equal(HttpStatusCode.Created, issued.StatusCode);
        var before = await fixture.ReadStateAsync();

        using var stale = await fixture.Client.PostAsJsonAsync(BatchUrl,
            new CheckoutBatchRequest(fixture.Students[0].Id,
                [laptop.Id, fixture.Items[5].Id], Day.AddDays(2)));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        await fixture.AssertUniqueViolationAsync(db => db.Borrowings.Add(
            new Borrowing(0, fixture.Students[0].Id, laptop.Id, Day, Day.AddDays(2))));
        Assert.Single(before.Loans, loan => loan.EquipmentId == laptop.Id &&
            loan.Status == BorrowingStatus.Active);
        Assert.True(Assert.Single(before.Equipment, item => item.Id == fixture.Items[5].Id).IsAvailable);
        await fixture.AssertStateAsync(before);
    }

    [Fact]
    public async Task TC6_E06_OptionalFieldsClearAndProtectedEditsFail()
    {
        using var fixture = await Fixture.CreateAsync();
        var student = fixture.Students[0];
        var camera = fixture.Items[0];
        var studentUrl = $"{StudentsUrl}/{student.Id}";
        var equipmentUrl = $"{EquipmentUrl}/{camera.Id}";

        using var studentClear = await fixture.Client.PutAsJsonAsync(studentUrl,
            new UpdateStudentRequest(student.StudentNumber, student.Name, null));
        using var equipmentClear = await fixture.Client.PutAsJsonAsync(equipmentUrl,
            new UpdateEquipmentRequest(camera.Identifier, camera.Name, null));
        Assert.Equal(HttpStatusCode.OK, studentClear.StatusCode);
        Assert.Equal(HttpStatusCode.OK, equipmentClear.StatusCode);
        var before = await fixture.ReadStateAsync();
        Assert.Null(Assert.Single(before.Students, row => row.Id == student.Id).Contact);
        var savedCamera = Assert.Single(before.Equipment, row => row.Id == camera.Id);
        Assert.Null(savedCamera.Description);
        Assert.False(savedCamera.IsAvailable);

        using var blank = await fixture.Client.PutAsJsonAsync(equipmentUrl,
            new UpdateEquipmentRequest(camera.Identifier, "", null));
        using var duplicate = await fixture.Client.PutAsJsonAsync(equipmentUrl,
            new UpdateEquipmentRequest("EQ-002", camera.Name, null));
        using var protectedEdit = await fixture.Client.PutAsJsonAsync(equipmentUrl,
            new { equipmentCode = camera.Identifier, name = camera.Name, isAvailable = true });
        Assert.Equal(HttpStatusCode.BadRequest, blank.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, protectedEdit.StatusCode);
        await fixture.AssertStateAsync(before);
    }

    [Fact]
    public async Task TC6_E08_FreshConnectionsReadCheckoutAndReturn()
    {
        using var fixture = await Fixture.CreateAsync();
        using var created = await fixture.Client.PostAsJsonAsync(StudentsUrl,
            new CreateStudentRequest("ST-500", "Persistence Student", null));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var student = Assert.IsType<StudentResponse>(
            await created.Content.ReadFromJsonAsync<StudentResponse>());
        Assert.Equal(student, await fixture.GetAsync<StudentResponse>($"{StudentsUrl}/{student.Id}"));
        var item = await fixture.CreateEquipmentAsync();

        using var issued = await fixture.Client.PostAsJsonAsync(LoansUrl,
            new BorrowSingleRequest(student.Id, item.Id, Day.AddDays(2)));
        Assert.Equal(HttpStatusCode.Created, issued.StatusCode);
        var loan = Assert.IsType<BorrowingResponse>(
            await issued.Content.ReadFromJsonAsync<BorrowingResponse>());
        var before = await fixture.ReadStateAsync();
        Assert.Contains((student.Id, student.StudentNumber, student.FullName, student.Contact, true), before.Students);
        Assert.Contains((item.Id, item.EquipmentCode, item.Name, item.Description, false), before.Equipment);
        Assert.Contains((loan.Id, student.Id, item.Id, BorrowingStatus.Active,
            Day.AddHours(2), Day.AddDays(2), null), before.Loans);

        using var returned = await fixture.Client.PostAsync($"{LoansUrl}/{loan.Id}/return", null);
        Assert.Equal(HttpStatusCode.OK, returned.StatusCode);
        var history = await fixture.GetAsync<BorrowingResponse>($"{LoansUrl}/{loan.Id}");
        Assert.Equal("Returned", history.Status);
        var after = await fixture.ReadStateAsync();
        Assert.Contains((loan.Id, student.Id, item.Id, BorrowingStatus.Returned,
            Day.AddHours(2), Day.AddDays(2), Day.AddHours(2)), after.Loans);
        Assert.Contains((item.Id, item.EquipmentCode, item.Name, item.Description, true), after.Equipment);
    }

    [Fact]
    public async Task TC6_E07a_UnreachableApiHasNoHttpResponse()
    {
        using var handler = new CheckoutTransport();
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost") };
        var api = new EquipmentBorrowingApiClient(http);

        var result = await api.GetEquipmentAsync();

        Assert.False(result.IsSuccess);
        Assert.True(result.IsConnectionFailure);
        Assert.Null(result.StatusCode);
        Assert.Equal("CONNECTION_REFUSED", result.ErrorCode);
        Assert.Equal(1, handler.RequestCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TC6_E07bc_ServerFaultAndLostAcknowledgementAreDistinguished(bool loseResponse)
    {
        using var fixture = await Fixture.CreateAsync();
        var before = await fixture.ReadStateAsync();
        using var handler = new CheckoutTransport(fixture.Factory.Server.CreateHandler(), loseResponse);
        using var http = new HttpClient(handler) { BaseAddress = fixture.Client.BaseAddress };
        var api = new EquipmentBorrowingApiClient(http);

        var studentId = fixture.Students[3].Id;
        int[] equipmentIds = [fixture.Items[1].Id, fixture.Items[5].Id];
        var result = await api.CheckoutBatchAsync(studentId, equipmentIds, Day.AddDays(2));
        Assert.False(result.IsSuccess);
        Assert.Equal(1, handler.RequestCount);

        if (!loseResponse)
        {
            Assert.Equal(HttpStatusCode.InternalServerError, handler.ReceivedStatus);
            Assert.True(result.IsServerError);
            Assert.Equal(500, result.StatusCode);
            Assert.Equal("INTERNAL_SERVER_ERROR", result.ErrorCode);
            Assert.Equal("A database failure occurred during checkout transaction. Changes were rolled back.",
                result.ErrorMessage);
            await fixture.AssertStateAsync(before);
            return;
        }

        Assert.Equal(HttpStatusCode.Created, handler.ReceivedStatus);
        Assert.Null(result.StatusCode);
        Assert.Equal("CHECKOUT_OUTCOME_UNKNOWN", result.ErrorCode);
        Assert.Contains("Check borrowing history before retrying", result.ErrorMessage);

        var after = await fixture.ReadStateAsync();
        var loans = after.Loans.Where(loan => loan.StudentId == studentId).ToArray();
        Assert.Equal(equipmentIds.OrderBy(id => id).ToArray(),
            loans.Select(loan => loan.EquipmentId).OrderBy(id => id).ToArray());
        Assert.All(loans, loan => Assert.Equal(BorrowingStatus.Active, loan.Status));
        Assert.Equal(before.Loans.Length + 2, after.Loans.Length);
        Assert.All(after.Equipment.Where(item => equipmentIds.Contains(item.Id)),
            item => Assert.False(item.IsAvailable));
        Assert.Equal(1, handler.RequestCount);
    }

    private sealed class CheckoutTransport(HttpMessageHandler? inner = null, bool loseResponse = false)
        : HttpMessageHandler
    {
        private readonly HttpMessageInvoker? server = inner is null ? null : new(inner);
        public int RequestCount { get; private set; }
        public HttpStatusCode? ReceivedStatus { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestCount++;
            if (server is null)
            {
                throw new HttpRequestException(HttpRequestError.ConnectionError, "Test connection refused.");
            }

            if (!loseResponse)
            {
                request.RequestUri = new UriBuilder(request.RequestUri!) { Query = "simulateFailure=true" }.Uri;
            }

            var response = await server.SendAsync(request, cancellationToken);
            ReceivedStatus = response.StatusCode;
            if (!loseResponse)
            {
                return response;
            }

            response.Dispose();
            throw new HttpRequestException(HttpRequestError.ResponseEnded, "Test response lost after commit.");
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                server?.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    private sealed record DatabaseState(
        (int Id, string Number, string Name, string? Contact, bool Eligible)[] Students,
        (int Id, string Code, string Name, string? Description, bool IsAvailable)[] Equipment,
        (int Id, int StudentId, int EquipmentId, BorrowingStatus Status,
            DateTime Borrowed, DateTime Due, DateTime? Returned)[] Loans);

    private sealed class CheckoutWriteProbe : SaveChangesInterceptor
    {
        public int RowsSaved { get; private set; }
        public bool Arm { get; set; }

        public override ValueTask<int> SavedChangesAsync(
            SaveChangesCompletedEventData eventData, int result,
            CancellationToken cancellationToken = default)
        {
            if (Arm && eventData.Context?.Database.CurrentTransaction != null)
            {
                RowsSaved += result;
            }

            return base.SavedChangesAsync(eventData, result, cancellationToken);
        }
    }

    private sealed class Fixture : IDisposable
    {
        private readonly WebApplicationFactory<Program> api = new();
        public WebApplicationFactory<Program> Factory { get; }
        public HttpClient Client { get; }
        public Student[] Students { get; } =
        [
            new(0, "ST-100", "Ada", "ada@example.test"), new(0, "ST-200", "Ben", isEligible: false),
            new(0, "ST-300", "Cara"), new(0, "ST-400", "Dani")
        ];
        public Equipment[] Items { get; } =
        [
            new(0, "EQ-001", "Camera", "Camera description", false), new(0, "EQ-002", "Laptop"),
            new(0, "EQ-003", "Projector"), new(0, "EQ-004", "Tablet", isAvailable: false),
            new(0, "EQ-005", "Microphone", isAvailable: false), new(0, "EQ-006", "Tripod"),
            new(0, "EQ-007", "Speaker")
        ];

        private Fixture(CheckoutWriteProbe? probe)
        {
            Factory = api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                if (probe is not null)
                {
                    services.ConfigureDbContext<EquipmentBorrowingDbContext>(options => options.AddInterceptors(probe));
                }

                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(new FixedClock());
            }));
            Client = Factory.CreateClient();
        }

        public static async Task<Fixture> CreateAsync(CheckoutWriteProbe? probe = null)
        {
            var connectionString = Environment.GetEnvironmentVariable("EQUIPMENT_BORROWING_DB_CONN");
            Assert.False(string.IsNullOrWhiteSpace(connectionString));
            Assert.Equal("equipbrrw_lab6test", new NpgsqlConnectionStringBuilder(connectionString).Database);

            var fixture = new Fixture(probe);
            try
            {
                await fixture.SeedAsync();
                return fixture;
            }
            catch
            {
                fixture.Dispose();
                throw;
            }
        }

        private async Task SeedAsync()
        {
            await using var scope = Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<EquipmentBorrowingDbContext>();
            Assert.Equal("equipbrrw_lab6test", db.Database.GetDbConnection().Database);

            await using var transaction = await db.Database.BeginTransactionAsync();
            await db.Borrowings.ExecuteDeleteAsync();
            await db.Equipment.ExecuteDeleteAsync();
            await db.Students.ExecuteDeleteAsync();
            db.Students.AddRange(Students);
            db.Equipment.AddRange(Items);
            await db.SaveChangesAsync();

            var returned = new Borrowing(0, Students[0].Id, Items[2].Id, Day.AddDays(-8), Day.AddDays(2));
            returned.MarkAsReturned(Day.AddDays(-2));
            db.Borrowings.AddRange(
                new Borrowing(0, Students[0].Id, Items[0].Id, Day.AddDays(-9), Day.AddDays(-1)),
                returned,
                new Borrowing(0, Students[2].Id, Items[3].Id, Day.AddDays(-7), Day.AddDays(2)),
                new Borrowing(0, Students[2].Id, Items[4].Id, Day.AddDays(-7), Day.AddDays(2)));
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        public async Task<T> GetAsync<T>(string url) where T : class
        {
            using var response = await Client.GetAsync(url);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return Assert.IsType<T>(await response.Content.ReadFromJsonAsync<T>());
        }

        public async Task<EquipmentResponse> CreateEquipmentAsync()
        {
            using var response = await Client.PostAsJsonAsync(EquipmentUrl,
                new CreateEquipmentRequest("EQ-008", "Oscilloscope", "Lab equipment"));
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            var item = Assert.IsType<EquipmentResponse>(
                await response.Content.ReadFromJsonAsync<EquipmentResponse>());
            Assert.True(item.Id > 0);
            Assert.Equal(new EquipmentResponse(item.Id, "EQ-008", "Oscilloscope", "Lab equipment", true), item);
            var location = Assert.IsType<Uri>(response.Headers.Location);
            Assert.Equal(item, await GetAsync<EquipmentResponse>(location.ToString()));
            return item;
        }

        public async Task<DatabaseState> ReadStateAsync()
        {
            await using var scope = Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<EquipmentBorrowingDbContext>();
            await db.Database.OpenConnectionAsync();

            var students = await db.Students.AsNoTracking().OrderBy(row => row.Id).ToListAsync();
            var equipment = await db.Equipment.AsNoTracking().OrderBy(row => row.Id).ToListAsync();
            var loans = await db.Borrowings.AsNoTracking().OrderBy(row => row.Id).ToListAsync();
            return new DatabaseState(
                students.Select(row => (row.Id, row.StudentNumber, row.Name, row.ContactInfo, row.IsEligible)).ToArray(),
                equipment.Select(row => (row.Id, row.Identifier, row.Name, row.Description, row.IsAvailable)).ToArray(),
                loans.Select(row => (row.Id, row.StudentId, row.EquipmentId, row.Status,
                    row.DateBorrowed, row.ExpectedReturnDate, row.ActualReturnDate)).ToArray());
        }

        public async Task AssertStateAsync(DatabaseState expected)
        {
            var actual = await ReadStateAsync();
            Assert.Equal(expected.Students, actual.Students);
            Assert.Equal(expected.Equipment, actual.Equipment);
            Assert.Equal(expected.Loans, actual.Loans);
        }

        public async Task AssertUniqueViolationAsync(Action<EquipmentBorrowingDbContext> add)
        {
            await using var scope = Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<EquipmentBorrowingDbContext>();
            add(db);
            var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(failure.InnerException).SqlState);
        }

        public void Dispose()
        {
            Client.Dispose();
            Factory.Dispose();
            api.Dispose();
        }
    }

    private sealed class FixedClock : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.FindSystemTimeZoneById("Asia/Manila");
        public override DateTimeOffset GetUtcNow() => new(Day.AddHours(2));
    }
}

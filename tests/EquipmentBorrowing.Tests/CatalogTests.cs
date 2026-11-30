using System.Net;
using System.Net.Http.Json;
using EquipmentBorrowing.Domain;
using EquipmentBorrowing.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace EquipmentBorrowing.Tests;

public class CatalogTests
{
    [Fact]
    public async Task TC6_U01_EmptyCatalogReturnsEmptyArray()
    {
        using var factory = CreateTestHost();
        using var client = factory.CreateClient();
        await SetCatalogAsync(factory);

        using var response = await client.GetAsync("/api/v1/equipment");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var items = Assert.IsType<CatalogItem[]>(
            await response.Content.ReadFromJsonAsync<CatalogItem[]>());
        Assert.Empty(items);
        Assert.Empty(await ReadCatalogAsync(factory));
    }

    [Fact]
    public async Task TC6_U01_SeededCatalogReturnsExactEquipment()
    {
        using var factory = CreateTestHost();
        using var client = factory.CreateClient();

        var equipment = CreateCatalog();
        await SetCatalogAsync(factory, equipment);
        var expected = ExpectedCatalog(equipment);

        using var response = await client.GetAsync("/api/v1/equipment");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var actual = Assert.IsType<CatalogItem[]>(
            await response.Content.ReadFromJsonAsync<CatalogItem[]>());
        Assert.Equal(expected, actual.OrderBy(item => item.EquipmentCode).ToArray());
        Assert.Equal(expected, await ReadCatalogAsync(factory));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TC6_U02_AvailableFilterReturnsExpectedEquipment(bool noneAvailable)
    {
        using var factory = CreateTestHost();
        using var client = factory.CreateClient();

        var equipment = CreateCatalog();
        if (noneAvailable)
        {
            foreach (var item in equipment.Where(item => item.IsAvailable))
            {
                item.MarkAsBorrowed();
            }
        }

        await SetCatalogAsync(factory, equipment);
        var expectedCatalog = ExpectedCatalog(equipment);

        using var response = await client.GetAsync("/api/v1/equipment?available=true");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var items = Assert.IsType<CatalogItem[]>(
            await response.Content.ReadFromJsonAsync<CatalogItem[]>());

        string[] expectedCodes = noneAvailable
            ? []
            : ["EQ-002", "EQ-003", "EQ-006", "EQ-007"];
        Assert.Equal(expectedCodes,
            items.Select(item => item.EquipmentCode).OrderBy(code => code).ToArray());
        Assert.All(items, item => Assert.True(item.IsAvailable));
        Assert.Equal(expectedCatalog, await ReadCatalogAsync(factory));
    }

    private static Equipment[] CreateCatalog() =>
    [
        new(0, "EQ-001", "Camera", isAvailable: false),
        new(0, "EQ-002", "Laptop"),
        new(0, "EQ-003", "Projector"),
        new(0, "EQ-004", "Tablet", isAvailable: false),
        new(0, "EQ-005", "Microphone", isAvailable: false),
        new(0, "EQ-006", "Tripod"),
        new(0, "EQ-007", "Speaker")
    ];

    private static WebApplicationFactory<Program> CreateTestHost()
    {
        var connectionString =
            Environment.GetEnvironmentVariable("EQUIPMENT_BORROWING_DB_CONN");

        Assert.False(string.IsNullOrWhiteSpace(connectionString),
            "Set EQUIPMENT_BORROWING_DB_CONN before running these tests.");
        Assert.Equal("equipbrrw_lab6test",
            new NpgsqlConnectionStringBuilder(connectionString).Database);

        return new WebApplicationFactory<Program>();
    }

    private static async Task SetCatalogAsync(
        WebApplicationFactory<Program> factory,
        params Equipment[] equipment)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EquipmentBorrowingDbContext>();
        Assert.Equal("equipbrrw_lab6test", db.Database.GetDbConnection().Database);

        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Borrowings.ExecuteDeleteAsync();
        await db.Equipment.ExecuteDeleteAsync();
        db.Equipment.AddRange(equipment);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    private static async Task<CatalogItem[]> ReadCatalogAsync(WebApplicationFactory<Program> factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EquipmentBorrowingDbContext>();

        return await db.Equipment.AsNoTracking()
            .OrderBy(item => item.Identifier)
            .Select(item => new CatalogItem(
                item.Id, item.Identifier, item.Name, item.IsAvailable))
            .ToArrayAsync();
    }

    private static CatalogItem[] ExpectedCatalog(Equipment[] equipment) =>
        equipment.OrderBy(item => item.Identifier)
            .Select(item => new CatalogItem(
                item.Id, item.Identifier, item.Name, item.IsAvailable))
            .ToArray();

    private sealed record CatalogItem(
        int Id, string EquipmentCode, string Name, bool IsAvailable);
}

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EquipmentBorrowing.Api.DTOs;
using EquipmentBorrowing.Domain;
using EquipmentBorrowing.Tests.Fixtures;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EquipmentBorrowing.Tests.Integration;

[Collection("PostgresIntegration")]
public class UseCaseBorrowingAndQueryTests
{
    private readonly PostgresApiFactory _factory;
    private readonly HttpClient _client;
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public UseCaseBorrowingAndQueryTests(PostgresApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    // TC6-U03 — Single borrowing (UC-03; BR-08–11,14–16,19; API-10,13)
    [Fact]
    public async Task TC6_U03_SingleBorrowing_Returns201LocationAndPersistsActiveRecordAndUnavailableItem()
    {
        ControlledDatasetIds seed = await _factory.ResetControlledDatasetAsync();

        var postResp = await _client.PostAsJsonAsync("/api/v1/borrowings", new
        {
            studentId = seed.S4Id,
            equipmentId = seed.E2Id,
            expectedReturnDate = "2026-11-12" // D + 2
        });

        Assert.Equal(HttpStatusCode.Created, postResp.StatusCode);
        Assert.NotNull(postResp.Headers.Location);

        var created = await postResp.Content.ReadFromJsonAsync<BorrowingResponseDto>(JsonOptions);
        Assert.NotNull(created);
        Assert.True(created!.Id > 0);
        Assert.Equal(seed.S4Id, created.StudentId);
        Assert.Equal(seed.E2Id, created.EquipmentId);
        Assert.Equal(seed.FixedDateD, created.BorrowedDate);
        Assert.Equal(new DateOnly(2026, 11, 12), created.ExpectedReturnDate);
        Assert.Equal("Active", created.Status);
        Assert.Null(created.ReturnedDate);

        var getResp = await _client.GetAsync(postResp.Headers.Location);
        Assert.Equal(HttpStatusCode.OK, getResp.StatusCode);
        var fetched = await getResp.Content.ReadFromJsonAsync<BorrowingResponseDto>(JsonOptions);
        Assert.NotNull(fetched);
        Assert.Equal(created.Id, fetched!.Id);
        Assert.Equal("Active", fetched.Status);

        await using var freshDb = _factory.CreateFreshDbContext();
        var dbBorrowing = await freshDb.Borrowings.AsNoTracking().SingleOrDefaultAsync(b => b.Id == created.Id);
        Assert.NotNull(dbBorrowing);
        Assert.Equal(seed.S4Id, dbBorrowing!.StudentId);
        Assert.Equal(seed.E2Id, dbBorrowing.EquipmentId);
        Assert.Equal(BorrowingStatus.Active, dbBorrowing.Status);

        var dbE2 = await freshDb.Equipment.AsNoTracking().SingleAsync(e => e.Id == seed.E2Id);
        Assert.False(dbE2.IsAvailable);
    }

    // TC6-U04 — Active borrowings (UC-04; BR-14,19; API-14)
    [Fact]
    public async Task TC6_U04_ActiveBorrowings_ReturnsExactActiveIdsWithRelatedRecordsAndExcludesReturnedE3()
    {
        ControlledDatasetIds seed = await _factory.ResetControlledDatasetAsync();

        var response = await _client.GetAsync("/api/v1/borrowings?status=Active");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var active = await response.Content.ReadFromJsonAsync<List<BorrowingResponseDto>>(JsonOptions);
        Assert.NotNull(active);
        Assert.Equal(3, active!.Count);

        var ids = active.Select(b => b.Id).OrderBy(id => id).ToArray();
        Assert.Equal([seed.B1ActiveE1Id, seed.B3ActiveE4Id, seed.B4ActiveE5Id], ids);
        Assert.DoesNotContain(active, b => b.Id == seed.B2ReturnedE3Id || b.EquipmentId == seed.E3Id);

        var b1 = active.Single(b => b.Id == seed.B1ActiveE1Id);
        Assert.Equal("Ada Cruz", b1.StudentName);
        Assert.Equal("ST-100", b1.StudentNumber);
        Assert.Equal("Camera", b1.EquipmentName);

        var b3 = active.Single(b => b.Id == seed.B3ActiveE4Id);
        Assert.Equal("Cara Lim", b3.StudentName);
        Assert.Equal("Tablet", b3.EquipmentName);

        await using var freshDb = _factory.CreateFreshDbContext();
        Assert.Equal(4, await freshDb.Borrowings.CountAsync());
    }

    // TC6-U05 — Return and history (UC-05; BR-10,13–14,19; API-12,13)
    [Fact]
    public async Task TC6_U05_ReturnAndHistory_TransitionsToReturnedDatedD_PreservesIdentityAndRejectsRepeat()
    {
        ControlledDatasetIds seed = await _factory.ResetControlledDatasetAsync();

        var returnResp = await _client.PostAsJsonAsync($"/api/v1/borrowings/{seed.B1ActiveE1Id}/return", new { });
        Assert.Equal(HttpStatusCode.OK, returnResp.StatusCode);

        var returned = await returnResp.Content.ReadFromJsonAsync<BorrowingResponseDto>(JsonOptions);
        Assert.NotNull(returned);
        Assert.Equal(seed.B1ActiveE1Id, returned!.Id);
        Assert.Equal("Returned", returned.Status);
        Assert.Equal(seed.FixedDateD, returned.ReturnedDate);

        var getResp = await _client.GetAsync($"/api/v1/borrowings/{seed.B1ActiveE1Id}");
        Assert.Equal(HttpStatusCode.OK, getResp.StatusCode);
        var fetched = await getResp.Content.ReadFromJsonAsync<BorrowingResponseDto>(JsonOptions);
        Assert.Equal("Returned", fetched!.Status);
        Assert.Equal(seed.S1Id, fetched.StudentId);
        Assert.Equal(seed.E1Id, fetched.EquipmentId);

        // Repeat return must fail with 409 Conflict
        var repeatResp = await _client.PostAsJsonAsync($"/api/v1/borrowings/{seed.B1ActiveE1Id}/return", new { });
        Assert.Equal(HttpStatusCode.Conflict, repeatResp.StatusCode);

        await using var freshDb = _factory.CreateFreshDbContext();
        var dbBorrowing = await freshDb.Borrowings.AsNoTracking().SingleAsync(b => b.Id == seed.B1ActiveE1Id);
        Assert.Equal(BorrowingStatus.Returned, dbBorrowing.Status);
        Assert.Equal(seed.FixedDateD, dbBorrowing.DateReturned);

        var dbE1 = await freshDb.Equipment.AsNoTracking().SingleAsync(e => e.Id == seed.E1Id);
        Assert.True(dbE1.IsAvailable);
    }

    // TC6-U06 — Atomic multi-item success (UC-06; BR-08–12,14–16,19; API-11)
    [Fact]
    public async Task TC6_U06_AtomicMultiItemSuccess_CreatesTwoBorrowingsAndMarksBothUnavailable()
    {
        ControlledDatasetIds seed = await _factory.ResetControlledDatasetAsync();

        var resp = await _client.PostAsJsonAsync("/api/v1/checkout-requests", new
        {
            studentId = seed.S4Id,
            equipmentIds = new[] { seed.E2Id, seed.E6Id },
            expectedReturnDate = "2026-11-12"
        });

        Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
        var result = await resp.Content.ReadFromJsonAsync<CheckoutMultipleResponseDto>(JsonOptions);
        Assert.NotNull(result);
        Assert.Equal(2, result!.Borrowings.Count);
        Assert.All(result.Borrowings, b =>
        {
            Assert.True(b.Id > 0);
            Assert.Equal(seed.S4Id, b.StudentId);
            Assert.Equal("Active", b.Status);
            Assert.Equal(seed.FixedDateD, b.BorrowedDate);
        });
        Assert.Equal([seed.E2Id, seed.E6Id], result.Borrowings.Select(b => b.EquipmentId).OrderBy(id => id).ToArray());

        await using var freshDb = _factory.CreateFreshDbContext();
        var s4Active = await freshDb.Borrowings.AsNoTracking()
            .Where(b => b.StudentId == seed.S4Id && b.Status == BorrowingStatus.Active)
            .ToListAsync();
        Assert.Equal(2, s4Active.Count);
        Assert.False((await freshDb.Equipment.AsNoTracking().SingleAsync(e => e.Id == seed.E2Id)).IsAvailable);
        Assert.False((await freshDb.Equipment.AsNoTracking().SingleAsync(e => e.Id == seed.E6Id)).IsAvailable);
    }

    // TC6-U07 — Student history (UC-07; BR-14,19; API-03,15)
    [Fact]
    public async Task TC6_U07_StudentHistory_ReturnsS1HistoryEmptyForS4And404ForMissing()
    {
        ControlledDatasetIds seed = await _factory.ResetControlledDatasetAsync();

        var s1Resp = await _client.GetAsync($"/api/v1/students/{seed.S1Id}/borrowings");
        Assert.Equal(HttpStatusCode.OK, s1Resp.StatusCode);
        var s1History = await s1Resp.Content.ReadFromJsonAsync<List<BorrowingResponseDto>>(JsonOptions);
        Assert.NotNull(s1History);
        Assert.Equal(2, s1History!.Count);
        Assert.Contains(s1History, b => b.EquipmentId == seed.E1Id && b.Status == "Active" && b.BorrowedDate == new DateOnly(2026, 11, 1));
        Assert.Contains(s1History, b => b.EquipmentId == seed.E3Id && b.Status == "Returned" && b.ReturnedDate == new DateOnly(2026, 11, 8));

        var s4Resp = await _client.GetAsync($"/api/v1/students/{seed.S4Id}/borrowings");
        Assert.Equal(HttpStatusCode.OK, s4Resp.StatusCode);
        var s4History = await s4Resp.Content.ReadFromJsonAsync<List<BorrowingResponseDto>>(JsonOptions);
        Assert.NotNull(s4History);
        Assert.Empty(s4History!);

        var missingResp = await _client.GetAsync("/api/v1/students/999999/borrowings");
        Assert.Equal(HttpStatusCode.NotFound, missingResp.StatusCode);

        await using var freshDb = _factory.CreateFreshDbContext();
        Assert.Equal(4, await freshDb.Borrowings.CountAsync());
    }

    // TC6-U08 — Equipment history (UC-08; BR-14,19; API-07,16)
    [Fact]
    public async Task TC6_U08_EquipmentHistory_ReturnsRelationshipsEmptyAnd404ForMissing()
    {
        ControlledDatasetIds seed = await _factory.ResetControlledDatasetAsync();

        var e1Resp = await _client.GetAsync($"/api/v1/equipment/{seed.E1Id}/borrowings");
        Assert.Equal(HttpStatusCode.OK, e1Resp.StatusCode);
        var e1Hist = await e1Resp.Content.ReadFromJsonAsync<List<BorrowingResponseDto>>(JsonOptions);
        Assert.Single(e1Hist!);
        Assert.Equal(seed.S1Id, e1Hist![0].StudentId);
        Assert.Equal("Active", e1Hist[0].Status);

        var e3Resp = await _client.GetAsync($"/api/v1/equipment/{seed.E3Id}/borrowings");
        Assert.Equal(HttpStatusCode.OK, e3Resp.StatusCode);
        var e3Hist = await e3Resp.Content.ReadFromJsonAsync<List<BorrowingResponseDto>>(JsonOptions);
        Assert.Single(e3Hist!);
        Assert.Equal(seed.S1Id, e3Hist![0].StudentId);
        Assert.Equal("Returned", e3Hist[0].Status);

        var e2Resp = await _client.GetAsync($"/api/v1/equipment/{seed.E2Id}/borrowings");
        Assert.Equal(HttpStatusCode.OK, e2Resp.StatusCode);
        var e2Hist = await e2Resp.Content.ReadFromJsonAsync<List<BorrowingResponseDto>>(JsonOptions);
        Assert.Empty(e2Hist!);

        var missingResp = await _client.GetAsync("/api/v1/equipment/999999/borrowings");
        Assert.Equal(HttpStatusCode.NotFound, missingResp.StatusCode);

        await using var freshDb = _factory.CreateFreshDbContext();
        Assert.Equal(4, await freshDb.Borrowings.CountAsync());
    }

    // TC6-U09 — Search and ordering (UC-09; BR-17,19; API-14)
    [Fact]
    public async Task TC6_U09_SearchAndOrdering_CoversPartialCaseInsensitiveFiltersSortsAndDeterministicTies()
    {
        ControlledDatasetIds seed = await _factory.ResetControlledDatasetAsync();

        // 1. Partial case-insensitive search over student name, student number, equipment name
        var byName = await (await _client.GetAsync("/api/v1/borrowings?search=%20%20ada%20"))
            .Content.ReadFromJsonAsync<List<BorrowingResponseDto>>(JsonOptions);
        Assert.Equal(2, byName!.Count);
        Assert.All(byName, b => Assert.Equal(seed.S1Id, b.StudentId));

        var byNumber = await (await _client.GetAsync("/api/v1/borrowings?search=st-300"))
            .Content.ReadFromJsonAsync<List<BorrowingResponseDto>>(JsonOptions);
        Assert.Equal(2, byNumber!.Count);
        Assert.All(byNumber, b => Assert.Equal(seed.S3Id, b.StudentId));

        var byEquipName = await (await _client.GetAsync("/api/v1/borrowings?search=mic"))
            .Content.ReadFromJsonAsync<List<BorrowingResponseDto>>(JsonOptions);
        Assert.Single(byEquipName!);
        Assert.Equal(seed.E5Id, byEquipName![0].EquipmentId);

        // 2. Status filters
        var returnedOnly = await (await _client.GetAsync("/api/v1/borrowings?status=Returned"))
            .Content.ReadFromJsonAsync<List<BorrowingResponseDto>>(JsonOptions);
        Assert.Single(returnedOnly!);
        Assert.Equal(seed.B2ReturnedE3Id, returnedOnly![0].Id);

        // 3. Both sort fields & directions + tie-break stability (B3 & B4 share 2026-11-03 and 2026-11-12)
        var borrowedAsc = await (await _client.GetAsync("/api/v1/borrowings?sort=borrowedDate&direction=asc"))
            .Content.ReadFromJsonAsync<List<BorrowingResponseDto>>(JsonOptions);
        Assert.Equal(
            [seed.B1ActiveE1Id, seed.B2ReturnedE3Id, seed.B3ActiveE4Id, seed.B4ActiveE5Id],
            borrowedAsc!.Select(b => b.Id).ToArray());

        var borrowedDesc = await (await _client.GetAsync("/api/v1/borrowings?sort=borrowedDate&direction=desc"))
            .Content.ReadFromJsonAsync<List<BorrowingResponseDto>>(JsonOptions);
        // Equal-date ties (B3, B4 on 2026-11-03) break ascending by stable ID: B3 before B4
        Assert.Equal(
            [seed.B3ActiveE4Id, seed.B4ActiveE5Id, seed.B2ReturnedE3Id, seed.B1ActiveE1Id],
            borrowedDesc!.Select(b => b.Id).ToArray());

        var expectedAsc = await (await _client.GetAsync("/api/v1/borrowings?sort=expectedReturnDate&direction=asc"))
            .Content.ReadFromJsonAsync<List<BorrowingResponseDto>>(JsonOptions);
        // B1 (2026-11-09), then B2, B3, B4 (all 2026-11-12, broken by Id ascending)
        Assert.Equal(
            [seed.B1ActiveE1Id, seed.B2ReturnedE3Id, seed.B3ActiveE4Id, seed.B4ActiveE5Id],
            expectedAsc!.Select(b => b.Id).ToArray());

        var expectedDesc = await (await _client.GetAsync("/api/v1/borrowings?sort=expectedReturnDate&direction=desc"))
            .Content.ReadFromJsonAsync<List<BorrowingResponseDto>>(JsonOptions);
        // 2026-11-12 ties (B2, B3, B4) broken by Id ascending, then B1 (2026-11-09)
        Assert.Equal(
            [seed.B2ReturnedE3Id, seed.B3ActiveE4Id, seed.B4ActiveE5Id, seed.B1ActiveE1Id],
            expectedDesc!.Select(b => b.Id).ToArray());

        // 4. Combined filter + reset default + no match
        var combined = await (await _client.GetAsync("/api/v1/borrowings?search=ada&status=Active"))
            .Content.ReadFromJsonAsync<List<BorrowingResponseDto>>(JsonOptions);
        Assert.Single(combined!);
        Assert.Equal(seed.B1ActiveE1Id, combined![0].Id);

        var resetDefault = await (await _client.GetAsync("/api/v1/borrowings"))
            .Content.ReadFromJsonAsync<List<BorrowingResponseDto>>(JsonOptions);
        Assert.NotNull(resetDefault);
        Assert.Equal(borrowedAsc!.Select(b => b.Id), resetDefault!.Select(b => b.Id));

        var noMatches = await (await _client.GetAsync("/api/v1/borrowings?search=ZZZZ-NONE"))
            .Content.ReadFromJsonAsync<List<BorrowingResponseDto>>(JsonOptions);
        Assert.Empty(noMatches!);

        await using var freshDb = _factory.CreateFreshDbContext();
        Assert.Equal(4, await freshDb.Borrowings.CountAsync());
    }
}

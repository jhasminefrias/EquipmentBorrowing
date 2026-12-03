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
public class UseCaseEquipmentAndStudentTests
{
    private readonly PostgresApiFactory _factory;
    private readonly HttpClient _client;
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public UseCaseEquipmentAndStudentTests(PostgresApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    // TC6-U01 — Catalog (UC-01; BR-05–07,10,19; API-01)
    [Fact]
    public async Task TC6_U01_Catalog_ReturnsExactSevenSeededItems_AndEmptyArrayWhenCleared()
    {
        ControlledDatasetIds seed = await _factory.ResetControlledDatasetAsync();

        var response = await _client.GetAsync("/api/v1/equipment");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var items = await response.Content.ReadFromJsonAsync<List<EquipmentResponseDto>>(JsonOptions);
        Assert.NotNull(items);
        Assert.Equal(7, items!.Count);

        var byCode = items.ToDictionary(i => i.EquipmentCode);
        Assert.Equal(seed.E1Id, byCode["EQ-001"].Id);
        Assert.Equal("Camera", byCode["EQ-001"].Name);
        Assert.False(byCode["EQ-001"].IsAvailable);

        Assert.Equal(seed.E2Id, byCode["EQ-002"].Id);
        Assert.Equal("Laptop", byCode["EQ-002"].Name);
        Assert.True(byCode["EQ-002"].IsAvailable);

        Assert.Equal(seed.E3Id, byCode["EQ-003"].Id);
        Assert.Equal("Projector", byCode["EQ-003"].Name);
        Assert.True(byCode["EQ-003"].IsAvailable);

        Assert.False(byCode["EQ-004"].IsAvailable);
        Assert.False(byCode["EQ-005"].IsAvailable);
        Assert.True(byCode["EQ-006"].IsAvailable);
        Assert.True(byCode["EQ-007"].IsAvailable);

        await using (var db = _factory.CreateFreshDbContext())
        {
            Assert.Equal(7, await db.Equipment.CountAsync());
            Assert.Equal(4, await db.Borrowings.CountAsync());
        }

        // Empty catalog case
        await _factory.ClearDatabaseAsync();
        var emptyResponse = await _client.GetAsync("/api/v1/equipment");
        Assert.Equal(HttpStatusCode.OK, emptyResponse.StatusCode);
        var emptyItems = await emptyResponse.Content.ReadFromJsonAsync<List<EquipmentResponseDto>>(JsonOptions);
        Assert.NotNull(emptyItems);
        Assert.Empty(emptyItems!);
    }

    // TC6-U02 — Available filtering (UC-02; BR-10,19; API-01)
    [Fact]
    public async Task TC6_U02_AvailableFiltering_IncludesE2E3E6E7ExcludesE1E4E5_ThenEmpty()
    {
        await _factory.ResetControlledDatasetAsync();

        var response = await _client.GetAsync("/api/v1/equipment?available=true");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var available = await response.Content.ReadFromJsonAsync<List<EquipmentResponseDto>>(JsonOptions);
        Assert.NotNull(available);
        Assert.Equal(4, available!.Count);

        var codes = available.Select(e => e.EquipmentCode).OrderBy(c => c).ToArray();
        Assert.Equal(["EQ-002", "EQ-003", "EQ-006", "EQ-007"], codes);
        Assert.DoesNotContain(available, e => e.EquipmentCode is "EQ-001" or "EQ-004" or "EQ-005");
        Assert.All(available, e => Assert.True(e.IsAvailable));

        // Repeat when none available
        await using (var db = _factory.CreateFreshDbContext())
        {
            var all = await db.Equipment.ToListAsync();
            foreach (var item in all)
            {
                if (item.IsAvailable) item.MarkBorrowed();
            }
            await db.SaveChangesAsync();
        }

        var noneResponse = await _client.GetAsync("/api/v1/equipment?available=true");
        Assert.Equal(HttpStatusCode.OK, noneResponse.StatusCode);
        var noneItems = await noneResponse.Content.ReadFromJsonAsync<List<EquipmentResponseDto>>(JsonOptions);
        Assert.NotNull(noneItems);
        Assert.Empty(noneItems!);
    }

    // TC6-U12 — Register student (UC-12; BR-01–02,16,19; API-03,04)
    [Fact]
    public async Task TC6_U12_RegisterStudent_Returns201LocationAndPersistsFreshRow()
    {
        await _factory.ResetControlledDatasetAsync();

        var payload = new { studentNumber = "ST-500", fullName = "Eva Santos", contact = (string?)null };
        var createResp = await _client.PostAsJsonAsync("/api/v1/students", payload);

        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        Assert.NotNull(createResp.Headers.Location);

        var created = await createResp.Content.ReadFromJsonAsync<StudentResponseDto>(JsonOptions);
        Assert.NotNull(created);
        Assert.True(created!.Id > 0);
        Assert.Equal("ST-500", created.StudentNumber);
        Assert.Equal("Eva Santos", created.FullName);
        Assert.Null(created.Contact);
        Assert.True(created.IsEligible);

        var followResp = await _client.GetAsync(createResp.Headers.Location);
        Assert.Equal(HttpStatusCode.OK, followResp.StatusCode);
        var fetched = await followResp.Content.ReadFromJsonAsync<StudentResponseDto>(JsonOptions);
        Assert.Equal(created, fetched);

        await using var freshDb = _factory.CreateFreshDbContext();
        var dbStudent = await freshDb.Students.AsNoTracking().SingleOrDefaultAsync(s => s.Id == created.Id);
        Assert.NotNull(dbStudent);
        Assert.Equal("ST-500", dbStudent!.StudentNumber);
        Assert.Equal("Eva Santos", dbStudent.FullName);
        Assert.True(dbStudent.IsAllowedToBorrow);
    }

    // TC6-U13 — Update student (UC-13; BR-01–03,14,16,19; API-02,03,05,15)
    [Fact]
    public async Task TC6_U13_UpdateStudent_SearchMatchesAndPreservesBorrowingHistory()
    {
        ControlledDatasetIds seed = await _factory.ResetControlledDatasetAsync();

        // API-02 matching and no-match searches
        var matchResp = await _client.GetAsync("/api/v1/students?search=ST-100");
        Assert.Equal(HttpStatusCode.OK, matchResp.StatusCode);
        var matched = await matchResp.Content.ReadFromJsonAsync<List<StudentResponseDto>>(JsonOptions);
        Assert.NotNull(matched);
        Assert.Single(matched!);
        Assert.Equal(seed.S1Id, matched[0].Id);

        var noMatchResp = await _client.GetAsync("/api/v1/students?search=NO-SUCH-STUDENT");
        Assert.Equal(HttpStatusCode.OK, noMatchResp.StatusCode);
        var noMatched = await noMatchResp.Content.ReadFromJsonAsync<List<StudentResponseDto>>(JsonOptions);
        Assert.NotNull(noMatched);
        Assert.Empty(noMatched!);

        // GET S1, PUT changed name/contact, GET history
        var getResp = await _client.GetAsync($"/api/v1/students/{seed.S1Id}");
        Assert.Equal(HttpStatusCode.OK, getResp.StatusCode);

        var updateResp = await _client.PutAsJsonAsync($"/api/v1/students/{seed.S1Id}", new
        {
            studentNumber = "ST-100",
            fullName = "Ada Cruz-Mendoza",
            contact = "ada.mendoza@example.edu"
        });
        Assert.Equal(HttpStatusCode.OK, updateResp.StatusCode);

        var updated = await updateResp.Content.ReadFromJsonAsync<StudentResponseDto>(JsonOptions);
        Assert.NotNull(updated);
        Assert.Equal(seed.S1Id, updated!.Id);
        Assert.Equal("Ada Cruz-Mendoza", updated.FullName);
        Assert.Equal("ada.mendoza@example.edu", updated.Contact);

        var historyResp = await _client.GetAsync($"/api/v1/students/{seed.S1Id}/borrowings");
        Assert.Equal(HttpStatusCode.OK, historyResp.StatusCode);
        var history = await historyResp.Content.ReadFromJsonAsync<List<BorrowingResponseDto>>(JsonOptions);
        Assert.NotNull(history);
        Assert.Equal(2, history!.Count);
        Assert.Contains(history, b => b.Id == seed.B1ActiveE1Id && b.Status == "Active");
        Assert.Contains(history, b => b.Id == seed.B2ReturnedE3Id && b.Status == "Returned");

        // Fresh PostgreSQL connection verification
        await using var freshDb = _factory.CreateFreshDbContext();
        var dbStudent = await freshDb.Students.AsNoTracking().SingleAsync(s => s.Id == seed.S1Id);
        Assert.Equal("Ada Cruz-Mendoza", dbStudent.FullName);
        Assert.Equal("ada.mendoza@example.edu", dbStudent.ContactInfo);

        var dbBorrowings = await freshDb.Borrowings.AsNoTracking().Where(b => b.StudentId == seed.S1Id).ToListAsync();
        Assert.Equal(2, dbBorrowings.Count);
        Assert.Contains(dbBorrowings, b => b.Id == seed.B1ActiveE1Id && b.Status == BorrowingStatus.Active);
        Assert.Contains(dbBorrowings, b => b.Id == seed.B2ReturnedE3Id && b.Status == BorrowingStatus.Returned);
    }

    // TC6-U14 — Eligibility transitions (UC-14; BR-04,08,13–14,19; API-06,10,12)
    [Fact]
    public async Task TC6_U14_EligibilityTransitions_RestrictsNewLoanAllowsReturnThenReenables()
    {
        ControlledDatasetIds seed = await _factory.ResetControlledDatasetAsync();

        // 1. Restrict S1
        var restrictResp = await _client.PatchAsJsonAsync($"/api/v1/students/{seed.S1Id}/eligibility", new { isEligible = false });
        Assert.Equal(HttpStatusCode.OK, restrictResp.StatusCode);
        var restricted = await restrictResp.Content.ReadFromJsonAsync<StudentResponseDto>(JsonOptions);
        Assert.False(restricted!.IsEligible);

        // Idempotent repeat restriction
        var repeatRestrictResp = await _client.PatchAsJsonAsync($"/api/v1/students/{seed.S1Id}/eligibility", new { isEligible = false });
        Assert.Equal(HttpStatusCode.OK, repeatRestrictResp.StatusCode);

        // 2. Attempt E2 issue while restricted -> 409
        var deniedResp = await _client.PostAsJsonAsync("/api/v1/borrowings", new
        {
            studentId = seed.S1Id,
            equipmentId = seed.E2Id,
            expectedReturnDate = "2026-11-12"
        });
        Assert.Equal(HttpStatusCode.Conflict, deniedResp.StatusCode);

        // 3. Return E1 while restricted -> 200 OK (BR-13)
        var returnResp = await _client.PostAsJsonAsync($"/api/v1/borrowings/{seed.B1ActiveE1Id}/return", new { });
        Assert.Equal(HttpStatusCode.OK, returnResp.StatusCode);

        // 4. Permit S1 -> 200 OK
        var permitResp = await _client.PatchAsJsonAsync($"/api/v1/students/{seed.S1Id}/eligibility", new { isEligible = true });
        Assert.Equal(HttpStatusCode.OK, permitResp.StatusCode);
        var permitted = await permitResp.Content.ReadFromJsonAsync<StudentResponseDto>(JsonOptions);
        Assert.True(permitted!.IsEligible);

        // 5. Issue E2 -> 201 Created
        var issueResp = await _client.PostAsJsonAsync("/api/v1/borrowings", new
        {
            studentId = seed.S1Id,
            equipmentId = seed.E2Id,
            expectedReturnDate = "2026-11-12"
        });
        Assert.Equal(HttpStatusCode.Created, issueResp.StatusCode);

        await using var freshDb = _factory.CreateFreshDbContext();
        var s1Borrowings = await freshDb.Borrowings.AsNoTracking().Where(b => b.StudentId == seed.S1Id).ToListAsync();
        Assert.Equal(3, s1Borrowings.Count);
        Assert.Contains(s1Borrowings, b => b.Id == seed.B1ActiveE1Id && b.Status == BorrowingStatus.Returned);
        Assert.Contains(s1Borrowings, b => b.EquipmentId == seed.E2Id && b.Status == BorrowingStatus.Active);
    }

    // TC6-U15 — Register equipment (UC-15; BR-05–06,10,16,19; API-07,08)
    [Fact]
    public async Task TC6_U15_RegisterEquipment_PersistsAvailableAndRejectsDuplicate()
    {
        await _factory.ResetControlledDatasetAsync();

        var createResp = await _client.PostAsJsonAsync("/api/v1/equipment", new
        {
            equipmentCode = "EQ-008",
            name = "Oscilloscope",
            description = (string?)null
        });
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        Assert.NotNull(createResp.Headers.Location);

        var created = await createResp.Content.ReadFromJsonAsync<EquipmentResponseDto>(JsonOptions);
        Assert.NotNull(created);
        Assert.True(created!.Id > 0);
        Assert.Equal("EQ-008", created.EquipmentCode);
        Assert.True(created.IsAvailable);

        var followResp = await _client.GetAsync(createResp.Headers.Location);
        Assert.Equal(HttpStatusCode.OK, followResp.StatusCode);

        var dupResp = await _client.PostAsJsonAsync("/api/v1/equipment", new
        {
            equipmentCode = "EQ-001",
            name = "Duplicate Camera",
            description = "Should fail"
        });
        Assert.Equal(HttpStatusCode.Conflict, dupResp.StatusCode);

        await using var freshDb = _factory.CreateFreshDbContext();
        Assert.Equal(8, await freshDb.Equipment.CountAsync());
        var added = await freshDb.Equipment.AsNoTracking().SingleAsync(e => e.Id == created.Id);
        Assert.Equal("EQ-008", added.AssetTag);
        Assert.True(added.IsAvailable);
    }

    // TC6-U16 — Update equipment (UC-16; BR-05–07,10,14,16,19; API-07,09,16)
    [Fact]
    public async Task TC6_U16_UpdateEquipment_UpdatesDescriptiveFieldsWithoutChangingAvailabilityOrHistory()
    {
        ControlledDatasetIds seed = await _factory.ResetControlledDatasetAsync();

        var updateResp = await _client.PutAsJsonAsync($"/api/v1/equipment/{seed.E1Id}", new
        {
            equipmentCode = "EQ-001",
            name = "Mirrorless Camera",
            description = "Upgraded body with 24-70mm lens"
        });
        Assert.Equal(HttpStatusCode.OK, updateResp.StatusCode);

        var updated = await updateResp.Content.ReadFromJsonAsync<EquipmentResponseDto>(JsonOptions);
        Assert.NotNull(updated);
        Assert.Equal(seed.E1Id, updated!.Id);
        Assert.Equal("Mirrorless Camera", updated.Name);
        Assert.Equal("Upgraded body with 24-70mm lens", updated.Description);
        Assert.False(updated.IsAvailable);

        var historyResp = await _client.GetAsync($"/api/v1/equipment/{seed.E1Id}/borrowings");
        Assert.Equal(HttpStatusCode.OK, historyResp.StatusCode);
        var history = await historyResp.Content.ReadFromJsonAsync<List<BorrowingResponseDto>>(JsonOptions);
        Assert.NotNull(history);
        Assert.Single(history!);
        Assert.Equal(seed.B1ActiveE1Id, history[0].Id);
        Assert.Equal(seed.S1Id, history[0].StudentId);
        Assert.Equal("Active", history[0].Status);

        await using var freshDb = _factory.CreateFreshDbContext();
        var dbItem = await freshDb.Equipment.AsNoTracking().SingleAsync(e => e.Id == seed.E1Id);
        Assert.Equal("Mirrorless Camera", dbItem.Name);
        Assert.False(dbItem.IsAvailable);
    }
}

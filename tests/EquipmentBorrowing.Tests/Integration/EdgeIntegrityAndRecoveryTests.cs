using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using EquipmentBorrowing.Api.DTOs;
using EquipmentBorrowing.Desktop.Services;
using EquipmentBorrowing.Desktop.ViewModels;
using EquipmentBorrowing.Domain;
using EquipmentBorrowing.Tests.Fixtures;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace EquipmentBorrowing.Tests.Integration;

[Collection("PostgresIntegration")]
public class EdgeIntegrityAndRecoveryTests
{
    private readonly PostgresApiFactory _factory;
    private readonly HttpClient _client;
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public EdgeIntegrityAndRecoveryTests(PostgresApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    // TC6-E01 — Normalized uniqueness (UC-12–13,15–16; BR-01,03,05,07,16; API-04,05,08,09)
    [Fact]
    public async Task TC6_E01_NormalizedUniqueness_ApiAndDirectPostgresRejectCaseAndWhitespaceVariants()
    {
        ControlledDatasetIds seed = await _factory.ResetControlledDatasetAsync();

        // API duplicate case/whitespace on POST and PUT for Student & Equipment
        var dupStudentPost = await _client.PostAsJsonAsync("/api/v1/students", new
        {
            studentNumber = "  st-100 ",
            fullName = "Duplicate Variant",
            contact = (string?)null
        });
        Assert.Equal(HttpStatusCode.Conflict, dupStudentPost.StatusCode);

        var dupStudentPut = await _client.PutAsJsonAsync($"/api/v1/students/{seed.S2Id}", new
        {
            studentNumber = "st-100  ",
            fullName = "Ben Diaz",
            contact = (string?)null
        });
        Assert.Equal(HttpStatusCode.Conflict, dupStudentPut.StatusCode);

        var dupEquipPost = await _client.PostAsJsonAsync("/api/v1/equipment", new
        {
            equipmentCode = " eq-001 ",
            name = "Duplicate Variant",
            description = (string?)null
        });
        Assert.Equal(HttpStatusCode.Conflict, dupEquipPost.StatusCode);

        var dupEquipPut = await _client.PutAsJsonAsync($"/api/v1/equipment/{seed.E2Id}", new
        {
            equipmentCode = "  EQ-001",
            name = "Laptop",
            description = (string?)null
        });
        Assert.Equal(HttpStatusCode.Conflict, dupEquipPut.StatusCode);

        // Direct PostgreSQL bypass attempt must fail at database unique index level (SqlState 23505)
        await using (var conn = await _factory.OpenFreshNpgsqlConnectionAsync())
        {
            await using var cmdStudent = new NpgsqlCommand(
                """INSERT INTO "Students" ("StudentNumber", "FullName", "IsAllowedToBorrow", "MaximumActiveBorrowings") VALUES ('  st-100 ', 'Bypass Student', TRUE, 3);""",
                conn);
            var pgStudentEx = await Assert.ThrowsAsync<PostgresException>(() => cmdStudent.ExecuteNonQueryAsync());
            Assert.Equal(PostgresErrorCodes.UniqueViolation, pgStudentEx.SqlState);

            await using var cmdEquip = new NpgsqlCommand(
                """INSERT INTO "Equipment" ("AssetTag", "Name", "IsAvailable") VALUES (' eq-001 ', 'Bypass Equipment', TRUE);""",
                conn);
            var pgEquipEx = await Assert.ThrowsAsync<PostgresException>(() => cmdEquip.ExecuteNonQueryAsync());
            Assert.Equal(PostgresErrorCodes.UniqueViolation, pgEquipEx.SqlState);
        }

        // Fresh counts remain unchanged
        await using var freshDb = _factory.CreateFreshDbContext();
        Assert.Equal(4, await freshDb.Students.CountAsync());
        Assert.Equal(7, await freshDb.Equipment.CountAsync());
    }

    // TC6-E02 — Limit boundaries (UC-03,06; BR-08–12,15; API-10,11)
    [Fact]
    public async Task TC6_E02_LimitBoundaries_EnforcesMaxThreeAcrossSingleAndMultiResetPerSubcase()
    {
        // Subcase 2a: Reset -> S3 (2 active) + E2 via API-10 -> reaches 3 active (201)
        ControlledDatasetIds seedA = await _factory.ResetControlledDatasetAsync();
        var respA = await _client.PostAsJsonAsync("/api/v1/borrowings", new
        {
            studentId = seedA.S3Id,
            equipmentId = seedA.E2Id,
            expectedReturnDate = "2026-11-12"
        });
        Assert.Equal(HttpStatusCode.Created, respA.StatusCode);

        await using (var dbA = _factory.CreateFreshDbContext())
        {
            Assert.Equal(3, await dbA.Borrowings.CountAsync(b => b.StudentId == seedA.S3Id && b.Status == BorrowingStatus.Active));
            Assert.False((await dbA.Equipment.AsNoTracking().SingleAsync(e => e.Id == seedA.E2Id)).IsAvailable);
        }

        // Subcase 2b: Reset -> S1 (1 active) + E2, E6 via API-11 -> reaches 3 active (201)
        ControlledDatasetIds seedB = await _factory.ResetControlledDatasetAsync();
        var respB = await _client.PostAsJsonAsync("/api/v1/checkout-requests", new
        {
            studentId = seedB.S1Id,
            equipmentIds = new[] { seedB.E2Id, seedB.E6Id },
            expectedReturnDate = "2026-11-12"
        });
        Assert.Equal(HttpStatusCode.Created, respB.StatusCode);
        var bodyB = await respB.Content.ReadFromJsonAsync<CheckoutMultipleResponseDto>(JsonOptions);
        Assert.Equal(2, bodyB!.Borrowings.Count);

        await using (var dbB = _factory.CreateFreshDbContext())
        {
            Assert.Equal(3, await dbB.Borrowings.CountAsync(b => b.StudentId == seedB.S1Id && b.Status == BorrowingStatus.Active));
            Assert.False((await dbB.Equipment.AsNoTracking().SingleAsync(e => e.Id == seedB.E2Id)).IsAvailable);
            Assert.False((await dbB.Equipment.AsNoTracking().SingleAsync(e => e.Id == seedB.E6Id)).IsAvailable);
        }

        // Subcase 2c: Reset -> S3 (2 active) + E2, E6 via API-11 -> 409 over-limit, zero partial writes
        ControlledDatasetIds seedC = await _factory.ResetControlledDatasetAsync();
        var respC = await _client.PostAsJsonAsync("/api/v1/checkout-requests", new
        {
            studentId = seedC.S3Id,
            equipmentIds = new[] { seedC.E2Id, seedC.E6Id },
            expectedReturnDate = "2026-11-12"
        });
        Assert.Equal(HttpStatusCode.Conflict, respC.StatusCode);
        var errC = await respC.Content.ReadFromJsonAsync<ErrorResponseDto>(JsonOptions);
        Assert.NotNull(errC);
        Assert.False(string.IsNullOrWhiteSpace(errC!.Code));

        await using var dbC = _factory.CreateFreshDbContext();
        Assert.Equal(2, await dbC.Borrowings.CountAsync(b => b.StudentId == seedC.S3Id && b.Status == BorrowingStatus.Active));
        Assert.Equal(4, await dbC.Borrowings.CountAsync());
        Assert.True((await dbC.Equipment.AsNoTracking().SingleAsync(e => e.Id == seedC.E2Id)).IsAvailable);
        Assert.True((await dbC.Equipment.AsNoTracking().SingleAsync(e => e.Id == seedC.E6Id)).IsAvailable);
    }

    // TC6-E03 — Protocol errors (UC-03,06,09,12,15; BR-08–12,17–18; API-04,08,10,11,14)
    [Fact]
    public async Task TC6_E03_ProtocolErrors_ReturnsExactStatusesWithSafeErrorBodiesAndNoWrites()
    {
        ControlledDatasetIds seed = await _factory.ResetControlledDatasetAsync();

        // 1. 400 Invalid JSON syntax
        using var malformedContent = new StringContent("{ invalid json", Encoding.UTF8, "application/json");
        var badJsonResp = await _client.PostAsync("/api/v1/students", malformedContent);
        Assert.Equal(HttpStatusCode.BadRequest, badJsonResp.StatusCode);
        await AssertSafeErrorBodyAsync(badJsonResp);

        // 2. 400 Invalid fields/date/duplicates/status filter
        var badDateResp = await _client.PostAsJsonAsync("/api/v1/borrowings", new
        {
            studentId = seed.S4Id,
            equipmentId = seed.E2Id,
            expectedReturnDate = "2026-11-10" // Equal to D -> must be > D
        });
        Assert.Equal(HttpStatusCode.BadRequest, badDateResp.StatusCode);
        await AssertSafeErrorBodyAsync(badDateResp);

        var singleMultiResp = await _client.PostAsJsonAsync("/api/v1/checkout-requests", new
        {
            studentId = seed.S4Id,
            equipmentIds = new[] { seed.E2Id },
            expectedReturnDate = "2026-11-12"
        });
        Assert.Equal(HttpStatusCode.BadRequest, singleMultiResp.StatusCode);
        await AssertSafeErrorBodyAsync(singleMultiResp);

        var dupMultiResp = await _client.PostAsJsonAsync("/api/v1/checkout-requests", new
        {
            studentId = seed.S4Id,
            equipmentIds = new[] { seed.E2Id, seed.E2Id },
            expectedReturnDate = "2026-11-12"
        });
        Assert.Equal(HttpStatusCode.BadRequest, dupMultiResp.StatusCode);
        await AssertSafeErrorBodyAsync(dupMultiResp);

        var badStatusResp = await _client.GetAsync("/api/v1/borrowings?status=BrokenStatus");
        Assert.Equal(HttpStatusCode.BadRequest, badStatusResp.StatusCode);
        await AssertSafeErrorBodyAsync(badStatusResp);

        // 3. 404 Missing resource & unknown route
        var missingStudentResp = await _client.GetAsync("/api/v1/students/999999");
        Assert.Equal(HttpStatusCode.NotFound, missingStudentResp.StatusCode);
        await AssertSafeErrorBodyAsync(missingStudentResp);

        var unknownRouteResp = await _client.GetAsync("/api/v1/unknown-endpoint");
        Assert.Equal(HttpStatusCode.NotFound, unknownRouteResp.StatusCode);
        await AssertSafeErrorBodyAsync(unknownRouteResp);

        // 4. 405 Unsupported method on known route
        var wrongMethodResp = await _client.DeleteAsync($"/api/v1/students/{seed.S1Id}");
        Assert.Equal(HttpStatusCode.MethodNotAllowed, wrongMethodResp.StatusCode);
        await AssertSafeErrorBodyAsync(wrongMethodResp);

        // 5. 409 Business conflict (ineligible S2)
        var ineligibleResp = await _client.PostAsJsonAsync("/api/v1/borrowings", new
        {
            studentId = seed.S2Id,
            equipmentId = seed.E2Id,
            expectedReturnDate = "2026-11-12"
        });
        Assert.Equal(HttpStatusCode.Conflict, ineligibleResp.StatusCode);
        await AssertSafeErrorBodyAsync(ineligibleResp);

        await using var freshDb = _factory.CreateFreshDbContext();
        Assert.Equal(4, await freshDb.Students.CountAsync());
        Assert.Equal(7, await freshDb.Equipment.CountAsync());
        Assert.Equal(4, await freshDb.Borrowings.CountAsync());
    }

    // TC6-E04 — PostgreSQL rollback (UC-06; BR-12,15–16,18; API-11)
    [Fact]
    public async Task TC6_E04_PostgresRollback_FaultAfterRealPostgresWriteInsideTransactionRollsBackCompletely()
    {
        ControlledDatasetIds seed = await _factory.ResetControlledDatasetAsync();

        // Baseline read via fresh PostgreSQL connection
        await using (var baselineDb = _factory.CreateFreshDbContext())
        {
            Assert.Equal(4, await baselineDb.Borrowings.CountAsync());
            Assert.True((await baselineDb.Equipment.AsNoTracking().SingleAsync(e => e.Id == seed.E2Id)).IsAvailable);
            Assert.True((await baselineDb.Equipment.AsNoTracking().SingleAsync(e => e.Id == seed.E6Id)).IsAvailable);
        }

        // Induce fault after writes inside transaction before commit
        _factory.FaultControl.ThrowBeforeCommit = true;

        var resp = await _client.PostAsJsonAsync("/api/v1/checkout-requests", new
        {
            studentId = seed.S4Id,
            equipmentIds = new[] { seed.E2Id, seed.E6Id },
            expectedReturnDate = "2026-11-12"
        });

        Assert.True(_factory.FaultControl.FaultReachedAfterWrite);
        Assert.Equal(6, _factory.FaultControl.ObservedUncommittedBorrowingsInTransaction); // 4 baseline + 2 uncommitted writes
        Assert.Equal(HttpStatusCode.InternalServerError, resp.StatusCode);
        await AssertSafeErrorBodyAsync(resp);

        // Verify rollback through an independent fresh PostgreSQL connection
        await using var conn = await _factory.OpenFreshNpgsqlConnectionAsync();
        await using var countCmd = new NpgsqlCommand("""SELECT COUNT(*) FROM "Borrowings";""", conn);
        long persistedBorrowingCount = (long)(await countCmd.ExecuteScalarAsync())!;
        Assert.Equal(4L, persistedBorrowingCount);

        await using var availCmd = new NpgsqlCommand(
            """SELECT COUNT(*) FROM "Equipment" WHERE "Id" IN (@e2, @e6) AND "IsAvailable" = TRUE;""",
            conn);
        availCmd.Parameters.AddWithValue("e2", seed.E2Id);
        availCmd.Parameters.AddWithValue("e6", seed.E6Id);
        long stillAvailableCount = (long)(await availCmd.ExecuteScalarAsync())!;
        Assert.Equal(2L, stillAvailableCount);
    }

    // TC6-E05 — Stale and conflicting state (UC-03,06; BR-10,15–16; API-10,11)
    [Fact]
    public async Task TC6_E05_StaleAndConflictingState_RejectsStaleApiAndDirectPostgresDuplicateActiveRow()
    {
        ControlledDatasetIds seed = await _factory.ResetControlledDatasetAsync();

        // 1. Observe E2 available
        var observed = await (await _client.GetAsync($"/api/v1/equipment/{seed.E2Id}"))
            .Content.ReadFromJsonAsync<EquipmentResponseDto>(JsonOptions);
        Assert.True(observed!.IsAvailable);

        // 2. Borrow E2 in another request (S4 takes E2)
        var firstIssue = await _client.PostAsJsonAsync("/api/v1/borrowings", new
        {
            studentId = seed.S4Id,
            equipmentId = seed.E2Id,
            expectedReturnDate = "2026-11-12"
        });
        Assert.Equal(HttpStatusCode.Created, firstIssue.StatusCode);

        // 3. Submit stale single and stale multi requests for E2 -> both 409 Conflict
        var staleSingle = await _client.PostAsJsonAsync("/api/v1/borrowings", new
        {
            studentId = seed.S1Id,
            equipmentId = seed.E2Id,
            expectedReturnDate = "2026-11-12"
        });
        Assert.Equal(HttpStatusCode.Conflict, staleSingle.StatusCode);

        var staleMulti = await _client.PostAsJsonAsync("/api/v1/checkout-requests", new
        {
            studentId = seed.S1Id,
            equipmentIds = new[] { seed.E2Id, seed.E6Id },
            expectedReturnDate = "2026-11-12"
        });
        Assert.Equal(HttpStatusCode.Conflict, staleMulti.StatusCode);

        // 4. Directly attempt second active row in PostgreSQL -> partial unique index IX_Borrowings_EquipmentId rejects (23505)
        await using (var conn = await _factory.OpenFreshNpgsqlConnectionAsync())
        {
            await using var cmd = new NpgsqlCommand(
                """
                INSERT INTO "Borrowings" ("StudentId", "EquipmentId", "DateBorrowed", "ExpectedReturnDate", "Status")
                VALUES (@s1, @e2, DATE '2026-11-10', DATE '2026-11-12', 0);
                """,
                conn);
            cmd.Parameters.AddWithValue("s1", seed.S1Id);
            cmd.Parameters.AddWithValue("e2", seed.E2Id);

            var pgEx = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
            Assert.Equal(PostgresErrorCodes.UniqueViolation, pgEx.SqlState);
        }

        // Verify fresh state: 1 active E2 record (S4), E6 untouched and still available
        await using var freshDb = _factory.CreateFreshDbContext();
        var activeE2 = await freshDb.Borrowings.AsNoTracking()
            .Where(b => b.EquipmentId == seed.E2Id && b.Status == BorrowingStatus.Active)
            .ToListAsync();
        Assert.Single(activeE2);
        Assert.Equal(seed.S4Id, activeE2[0].StudentId);
        Assert.True((await freshDb.Equipment.AsNoTracking().SingleAsync(e => e.Id == seed.E6Id)).IsAvailable);
    }

    // TC6-E06 — Optional and protected fields (UC-13,16; BR-02–03,06–07,14,16; API-05,09)
    [Fact]
    public async Task TC6_E06_OptionalAndProtectedFields_ClearsNullRejectsBlankDuplicateAndProtectedIsAvailable()
    {
        ControlledDatasetIds seed = await _factory.ResetControlledDatasetAsync();

        // Clear optional student contact & equipment description with null
        var clearStudentResp = await _client.PutAsJsonAsync($"/api/v1/students/{seed.S1Id}", new
        {
            studentNumber = "ST-100",
            fullName = "Ada Cruz",
            contact = (string?)null
        });
        Assert.Equal(HttpStatusCode.OK, clearStudentResp.StatusCode);
        var clearedStudent = await clearStudentResp.Content.ReadFromJsonAsync<StudentResponseDto>(JsonOptions);
        Assert.Null(clearedStudent!.Contact);

        var clearEquipResp = await _client.PutAsJsonAsync($"/api/v1/equipment/{seed.E1Id}", new
        {
            equipmentCode = "EQ-001",
            name = "Camera",
            description = (string?)null
        });
        Assert.Equal(HttpStatusCode.OK, clearEquipResp.StatusCode);
        var clearedEquip = await clearEquipResp.Content.ReadFromJsonAsync<EquipmentResponseDto>(JsonOptions);
        Assert.Null(clearedEquip!.Description);
        Assert.False(clearedEquip.IsAvailable);

        // Reject blank required field (400)
        var blankResp = await _client.PutAsJsonAsync($"/api/v1/equipment/{seed.E1Id}", new
        {
            equipmentCode = "EQ-001",
            name = "   ",
            description = "Attempt"
        });
        Assert.Equal(HttpStatusCode.BadRequest, blankResp.StatusCode);

        // Reject duplicate identifier (409)
        var dupResp = await _client.PutAsJsonAsync($"/api/v1/equipment/{seed.E2Id}", new
        {
            equipmentCode = "EQ-001",
            name = "Laptop",
            description = "Attempt dup"
        });
        Assert.Equal(HttpStatusCode.Conflict, dupResp.StatusCode);

        // Reject protected isAvailable field in update payload (400)
        using var protectedPayload = new StringContent(
            """{"equipmentCode":"EQ-001","name":"Camera","description":"Attempt","isAvailable":true}""",
            Encoding.UTF8,
            "application/json");
        var protectedResp = await _client.PutAsync($"/api/v1/equipment/{seed.E1Id}", protectedPayload);
        Assert.Equal(HttpStatusCode.BadRequest, protectedResp.StatusCode);
        await AssertSafeErrorBodyAsync(protectedResp);

        // Fresh DB verification
        await using var freshDb = _factory.CreateFreshDbContext();
        var dbS1 = await freshDb.Students.AsNoTracking().SingleAsync(s => s.Id == seed.S1Id);
        Assert.Null(dbS1.ContactInfo);

        var dbE1 = await freshDb.Equipment.AsNoTracking().SingleAsync(e => e.Id == seed.E1Id);
        Assert.Null(dbE1.Description);
        Assert.False(dbE1.IsAvailable);
        Assert.Equal(1, await freshDb.Borrowings.CountAsync(b => b.EquipmentId == seed.E1Id && b.Status == BorrowingStatus.Active));
    }

    // TC6-E07 — Transport and uncertain outcome (UC-03,06; BR-18–19; API-10,11)
    [Fact]
    public async Task TC6_E07_TransportAndUncertainOutcome_DistinguishesUnreachableServer500AndUnknownCommit()
    {
        ControlledDatasetIds seed = await _factory.ResetControlledDatasetAsync();

        // E07a: Controlled HTTP test double simulates unreachable API (no HTTP response received)
        var unreachableHandler = new TransportStubHandler((req, _) =>
            throw new HttpRequestException(HttpRequestError.ConnectionError, "Connection refused (API stopped)."));
        using var unreachableHttp = new HttpClient(unreachableHandler) { BaseAddress = new Uri("http://localhost:5000") };
        var unreachableClient = new ApiClient(unreachableHttp);

        ApiOperationResult unreachableOp = await unreachableClient.BorrowEquipmentAsync(seed.S4Id, seed.E2Id, new DateOnly(2026, 11, 12));
        Assert.False(unreachableOp.Success);
        Assert.Equal(ApiOutcomeKind.Unreachable, unreachableOp.Outcome);
        Assert.Null(unreachableOp.StatusCode);

        var unreachableEx = await Assert.ThrowsAsync<ApiClientException>(() => unreachableClient.GetEquipmentAsync());
        Assert.Equal(ApiOutcomeKind.Unreachable, unreachableEx.Outcome);
        Assert.Null(unreachableEx.StatusCode);

        // E07b: Reachable API produces controlled safe 500 -> client distinguishes 500 from unreachable
        _factory.FaultControl.ThrowOnNextEquipmentRead = true;
        var realClient = new ApiClient(_factory.CreateClient());

        var serverEx = await Assert.ThrowsAsync<ApiClientException>(() => realClient.GetEquipmentAsync());
        Assert.Equal(ApiOutcomeKind.ServerError, serverEx.Outcome);
        Assert.Equal(500, serverEx.StatusCode);
        Assert.DoesNotContain("Password", serverEx.Message, StringComparison.OrdinalIgnoreCase);

        // E07c: Simulated loss of commit acknowledgement AFTER dispatch + genuine PostgreSQL verification
        // First dispatch hits the real API/PostgreSQL to commit S4/E2, then simulated network stream drops before client receives 201 ack
        var ackDropHandler = new CommitAckDropDelegatingHandler(_factory.CreateClient());
        using var ackDropHttp = new HttpClient(ackDropHandler) { BaseAddress = new Uri("http://localhost/") };
        var ackDropApiClient = new ApiClient(ackDropHttp);

        var vm = new EquipmentViewModel(ackDropApiClient);
        // Wait briefly for initial constructor refresh to finish
        for (int i = 0; i < 20 && vm.IsLoading; i++) await Task.Delay(25);

        vm.SelectedStudent = vm.Students.First(s => s.Id == seed.S4Id);
        vm.SelectedEquipment = vm.EquipmentItems.First(e => e.Id == seed.E2Id);
        vm.ExpectedReturnDate = new DateTimeOffset(2026, 11, 12, 0, 0, 0, TimeSpan.Zero);

        int getsBeforeBorrow = ackDropHandler.GetRequests;
        await vm.BorrowAsync();

        // Client must report unknown outcome, NOT automatically retry POST (exact count = 1), and perform read-only GET check
        Assert.Equal(1, ackDropHandler.PostBorrowRequests);
        Assert.True(vm.HasUnknownOutcome);
        Assert.False(vm.IsSuccess);
        Assert.Contains("unknown", vm.StatusMessage!, StringComparison.OrdinalIgnoreCase);
        Assert.True(ackDropHandler.GetRequests > getsBeforeBorrow);

        // Genuine fresh PostgreSQL read confirms commit actually landed once (all-or-none, no double-borrow!)
        await using var freshDb = _factory.CreateFreshDbContext();
        var s4Loans = await freshDb.Borrowings.AsNoTracking().Where(b => b.StudentId == seed.S4Id).ToListAsync();
        Assert.Single(s4Loans);
        Assert.Equal(seed.E2Id, s4Loans[0].EquipmentId);
        Assert.False((await freshDb.Equipment.AsNoTracking().SingleAsync(e => e.Id == seed.E2Id)).IsAvailable);
    }

    // TC6-E08 — Fresh connections and actual API restart (UC-03,05,12,15; BR-13–14,19; API-03,07,10,12,13)
    [Fact]
    public async Task TC6_E08_FreshConnectionsAndActualApiRestart_PersistsRecordsAndReturnedHistory()
    {
        await _factory.ResetControlledDatasetAsync();

        // Part 1: Automated fresh-connection & disposed-context persistence checks via in-process API
        var stuResp = await _client.PostAsJsonAsync("/api/v1/students", new
        {
            studentNumber = "ST-901",
            fullName = "Rico Vega",
            contact = "rico@example.edu"
        });
        Assert.Equal(HttpStatusCode.Created, stuResp.StatusCode);
        var createdStudent = await stuResp.Content.ReadFromJsonAsync<StudentResponseDto>(JsonOptions);

        var eqResp = await _client.PostAsJsonAsync("/api/v1/equipment", new
        {
            equipmentCode = "EQ-901",
            name = "Signal Generator",
            description = "Bench RF"
        });
        Assert.Equal(HttpStatusCode.Created, eqResp.StatusCode);
        var createdEquipment = await eqResp.Content.ReadFromJsonAsync<EquipmentResponseDto>(JsonOptions);

        var borrowResp = await _client.PostAsJsonAsync("/api/v1/borrowings", new
        {
            studentId = createdStudent!.Id,
            equipmentId = createdEquipment!.Id,
            expectedReturnDate = "2026-11-12"
        });
        Assert.Equal(HttpStatusCode.Created, borrowResp.StatusCode);
        var createdBorrowing = await borrowResp.Content.ReadFromJsonAsync<BorrowingResponseDto>(JsonOptions);

        // Fresh context/connection check after borrow
        await using (var freshAfterBorrow = _factory.CreateFreshDbContext())
        {
            var s = await freshAfterBorrow.Students.AsNoTracking().SingleAsync(x => x.Id == createdStudent.Id);
            var e = await freshAfterBorrow.Equipment.AsNoTracking().SingleAsync(x => x.Id == createdEquipment.Id);
            var b = await freshAfterBorrow.Borrowings.AsNoTracking().SingleAsync(x => x.Id == createdBorrowing!.Id);
            Assert.Equal("ST-901", s.StudentNumber);
            Assert.False(e.IsAvailable);
            Assert.Equal(BorrowingStatus.Active, b.Status);
        }

        // Return item and verify via another fresh PostgreSQL connection
        var returnResp = await _client.PostAsJsonAsync($"/api/v1/borrowings/{createdBorrowing!.Id}/return", new { });
        Assert.Equal(HttpStatusCode.OK, returnResp.StatusCode);

        await using (var freshAfterReturn = _factory.CreateFreshDbContext())
        {
            var e = await freshAfterReturn.Equipment.AsNoTracking().SingleAsync(x => x.Id == createdEquipment.Id);
            var b = await freshAfterReturn.Borrowings.AsNoTracking().SingleAsync(x => x.Id == createdBorrowing.Id);
            Assert.True(e.IsAvailable);
            Assert.Equal(BorrowingStatus.Returned, b.Status);
            Assert.NotNull(b.DateReturned);
        }

        // Part 2: Real child-process API stop + restart verification harness
        string apiDllPath = Path.Combine(AppContext.BaseDirectory, "EquipmentBorrowing.Api.dll");
        Assert.True(File.Exists(apiDllPath), $"Expected API binary at {apiDllPath}");

        int port1 = GetFreeTcpPort();
        Process? proc1 = StartApiProcess(apiDllPath, port1, _factory.TestConnectionString);
        int restartStudentId;
        int restartEquipId;
        int restartBorrowId;
        try
        {
            using var http1 = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port1}") };
            await WaitForApiReadyAsync(http1);

            var sResp = await http1.PostAsJsonAsync("/api/v1/students", new { studentNumber = "ST-902", fullName = "Lia Tan", contact = (string?)null });
            Assert.Equal(HttpStatusCode.Created, sResp.StatusCode);
            restartStudentId = (await sResp.Content.ReadFromJsonAsync<StudentResponseDto>(JsonOptions))!.Id;

            var eResp = await http1.PostAsJsonAsync("/api/v1/equipment", new { equipmentCode = "EQ-902", name = "Logic Analyzer", description = (string?)null });
            Assert.Equal(HttpStatusCode.Created, eResp.StatusCode);
            restartEquipId = (await eResp.Content.ReadFromJsonAsync<EquipmentResponseDto>(JsonOptions))!.Id;

            DateOnly futureDate = DateOnly.FromDateTime(DateTime.Today.AddDays(3));
            var bResp = await http1.PostAsJsonAsync("/api/v1/borrowings", new { studentId = restartStudentId, equipmentId = restartEquipId, expectedReturnDate = futureDate });
            Assert.Equal(HttpStatusCode.Created, bResp.StatusCode);
            restartBorrowId = (await bResp.Content.ReadFromJsonAsync<BorrowingResponseDto>(JsonOptions))!.Id;

            var rResp = await http1.PostAsJsonAsync($"/api/v1/borrowings/{restartBorrowId}/return", new { });
            Assert.Equal(HttpStatusCode.OK, rResp.StatusCode);
        }
        finally
        {
            if (!proc1.HasExited)
            {
                proc1.Kill(entireProcessTree: true);
                await proc1.WaitForExitAsync();
            }
            proc1.Dispose();
        }

        // Start second brand-new API OS process and read persisted records back
        int port2 = GetFreeTcpPort();
        Process? proc2 = StartApiProcess(apiDllPath, port2, _factory.TestConnectionString);
        try
        {
            using var http2 = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port2}") };
            await WaitForApiReadyAsync(http2);

            var getStudent = await http2.GetAsync($"/api/v1/students/{restartStudentId}");
            var getEquip = await http2.GetAsync($"/api/v1/equipment/{restartEquipId}");
            var getBorrow = await http2.GetAsync($"/api/v1/borrowings/{restartBorrowId}");

            Assert.Equal(HttpStatusCode.OK, getStudent.StatusCode);
            Assert.Equal(HttpStatusCode.OK, getEquip.StatusCode);
            Assert.Equal(HttpStatusCode.OK, getBorrow.StatusCode);

            var stuAfter = await getStudent.Content.ReadFromJsonAsync<StudentResponseDto>(JsonOptions);
            var eqAfter = await getEquip.Content.ReadFromJsonAsync<EquipmentResponseDto>(JsonOptions);
            var borAfter = await getBorrow.Content.ReadFromJsonAsync<BorrowingResponseDto>(JsonOptions);

            Assert.Equal("ST-902", stuAfter!.StudentNumber);
            Assert.True(eqAfter!.IsAvailable);
            Assert.Equal("Returned", borAfter!.Status);
            Assert.NotNull(borAfter.ReturnedDate);

            // Cross-check with fresh NpgsqlConnection
            await using var conn = await _factory.OpenFreshNpgsqlConnectionAsync();
            await using var cmd = new NpgsqlCommand(
                """SELECT "Status", "DateReturned" FROM "Borrowings" WHERE "Id" = @id;""", conn);
            cmd.Parameters.AddWithValue("id", restartBorrowId);
            await using var reader = await cmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal((int)BorrowingStatus.Returned, reader.GetInt32(0));
            Assert.False(reader.IsDBNull(1));
        }
        finally
        {
            if (!proc2.HasExited)
            {
                proc2.Kill(entireProcessTree: true);
                await proc2.WaitForExitAsync();
            }
            proc2.Dispose();
        }
    }

    // R2 OpenAPI consistency verification across API-01 through API-16
    [Fact]
    public async Task R2_OpenApiDocument_PublishesAllSixteenContractsAndConsistentSchemas()
    {
        var resp = await _client.GetAsync("/swagger/v1/swagger.json");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);

        using JsonDocument doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        JsonElement paths = doc.RootElement.GetProperty("paths");

        (string Route, string Method, string[] ExpectedCodes)[] contracts =
        [
            ("/api/v1/equipment", "get", ["200", "400"]),
            ("/api/v1/students", "get", ["200", "400"]),
            ("/api/v1/students/{id}", "get", ["200", "404"]),
            ("/api/v1/students", "post", ["201", "400", "409"]),
            ("/api/v1/students/{id}", "put", ["200", "400", "404", "409"]),
            ("/api/v1/students/{id}/eligibility", "patch", ["200", "400", "404"]),
            ("/api/v1/equipment/{id}", "get", ["200", "404"]),
            ("/api/v1/equipment", "post", ["201", "400", "409"]),
            ("/api/v1/equipment/{id}", "put", ["200", "400", "404", "409"]),
            ("/api/v1/borrowings", "post", ["201", "400", "404", "409"]),
            ("/api/v1/checkout-requests", "post", ["201", "400", "404", "409"]),
            ("/api/v1/borrowings/{id}/return", "post", ["200", "404", "409"]),
            ("/api/v1/borrowings/{id}", "get", ["200", "404"]),
            ("/api/v1/borrowings", "get", ["200", "400"]),
            ("/api/v1/students/{id}/borrowings", "get", ["200", "404"]),
            ("/api/v1/equipment/{id}/borrowings", "get", ["200", "404"])
        ];

        foreach (var (route, method, expectedCodes) in contracts)
        {
            Assert.True(paths.TryGetProperty(route, out JsonElement pathItem), $"Missing OpenAPI route: {route}");
            Assert.True(pathItem.TryGetProperty(method, out JsonElement operation), $"Missing method {method} on {route}");
            JsonElement responses = operation.GetProperty("responses");
            foreach (string code in expectedCodes)
            {
                Assert.True(responses.TryGetProperty(code, out _), $"Missing response code {code} on {method.ToUpper()} {route}");
            }
        }
    }

    private static async Task AssertSafeErrorBodyAsync(HttpResponseMessage response)
    {
        string raw = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Password=", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("StackTrace", raw, StringComparison.OrdinalIgnoreCase);
        var err = JsonSerializer.Deserialize<ErrorResponseDto>(raw, JsonOptions);
        Assert.NotNull(err);
        Assert.False(string.IsNullOrWhiteSpace(err!.Code));
        Assert.False(string.IsNullOrWhiteSpace(err.Message));
    }

    private static int GetFreeTcpPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static Process StartApiProcess(string apiDllPath, int port, string dbConnectionString)
    {
        var psi = new ProcessStartInfo("dotnet", $"\"{apiDllPath}\" --urls \"http://127.0.0.1:{port}\"")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        psi.Environment["EQUIPMENT_DB_CONNECTION"] = dbConnectionString;
        psi.Environment["ASPNETCORE_ENVIRONMENT"] = "Development";
        return Process.Start(psi) ?? throw new InvalidOperationException("Failed to start API process.");
    }

    private static async Task WaitForApiReadyAsync(HttpClient client)
    {
        for (int i = 0; i < 40; i++)
        {
            try
            {
                using var resp = await client.GetAsync("/api/v1/equipment");
                if (resp.StatusCode == HttpStatusCode.OK)
                {
                    return;
                }
            }
            catch
            {
                // API still starting
            }
            await Task.Delay(250);
        }

        throw new TimeoutException("Timed out waiting for API process to listen.");
    }

    private sealed class TransportStubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _handler;

        public TransportStubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
        {
            _handler = handler;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => _handler(request, cancellationToken);
    }

    private sealed class CommitAckDropDelegatingHandler : HttpMessageHandler
    {
        private readonly HttpClient _realBackendClient;

        public int PostBorrowRequests { get; private set; }
        public int GetRequests { get; private set; }

        public CommitAckDropDelegatingHandler(HttpClient realBackendClient)
        {
            _realBackendClient = realBackendClient;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Get)
            {
                GetRequests++;
                return await _realBackendClient.GetAsync(request.RequestUri!.PathAndQuery, cancellationToken);
            }

            if (request.Method == HttpMethod.Post && request.RequestUri!.PathAndQuery.Contains("/borrowings"))
            {
                PostBorrowRequests++;
                // Dispatch real commit to PostgreSQL via API, then drop acknowledgement before returning response to client
                string json = await request.Content!.ReadAsStringAsync(cancellationToken);
                using var content = new StringContent(json, Encoding.UTF8, "application/json");
                using var realResponse = await _realBackendClient.PostAsync(request.RequestUri.PathAndQuery, content, cancellationToken);
                realResponse.EnsureSuccessStatusCode();

                throw new HttpRequestException(HttpRequestError.ResponseEnded, "Simulated network drop before commit acknowledgement.");
            }

            throw new NotSupportedException($"Unexpected request {request.Method} {request.RequestUri}");
        }
    }
}

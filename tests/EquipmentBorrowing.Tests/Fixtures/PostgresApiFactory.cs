using EquipmentBorrowing.Application.Interfaces;
using EquipmentBorrowing.Domain;
using EquipmentBorrowing.Infrastructure.Persistence;
using EquipmentBorrowing.Infrastructure.Repositories;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Xunit;

namespace EquipmentBorrowing.Tests.Fixtures;

public sealed class TestFaultControl
{
    public bool ThrowBeforeCommit { get; set; }
    public bool FaultReachedAfterWrite { get; set; }
    public int ObservedUncommittedBorrowingsInTransaction { get; set; }
    public bool ThrowOnNextEquipmentRead { get; set; }

    public void Reset()
    {
        ThrowBeforeCommit = false;
        FaultReachedAfterWrite = false;
        ObservedUncommittedBorrowingsInTransaction = 0;
        ThrowOnNextEquipmentRead = false;
    }
}

public sealed record ControlledDatasetIds(
    int S1Id,
    int S2Id,
    int S3Id,
    int S4Id,
    int E1Id,
    int E2Id,
    int E3Id,
    int E4Id,
    int E5Id,
    int E6Id,
    int E7Id,
    int B1ActiveE1Id,
    int B2ReturnedE3Id,
    int B3ActiveE4Id,
    int B4ActiveE5Id,
    DateOnly FixedDateD);

public sealed class PostgresApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public static readonly DateOnly FixedDateD = new(2026, 11, 10);

    public string TestConnectionString { get; }
    public TestFaultControl FaultControl { get; } = new();

    public PostgresApiFactory()
    {
        TestConnectionString = ResolveIsolatedTestConnectionString();
    }

    private static string ResolveIsolatedTestConnectionString()
    {
        string? explicitTestConn = Environment.GetEnvironmentVariable("EQUIPMENT_TEST_DB_CONNECTION");
        if (!string.IsNullOrWhiteSpace(explicitTestConn))
        {
            return explicitTestConn;
        }

        string? baseConn = Environment.GetEnvironmentVariable("EQUIPMENT_DB_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConn))
        {
            var config = new ConfigurationBuilder()
                .AddUserSecrets<Program>(optional: true)
                .Build();
            baseConn = config.GetConnectionString("DefaultConnection");
        }

        var builder = new NpgsqlConnectionStringBuilder(
            !string.IsNullOrWhiteSpace(baseConn)
                ? baseConn
                : "Host=localhost;Port=5432;Database=equipment_borrowing_test;Username=postgres;Password=postgres")
        {
            Database = "equipment_borrowing_test"
        };

        return builder.ConnectionString;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<EquipmentBorrowingDbContext>>();
            services.RemoveAll<EquipmentBorrowingDbContext>();
            services.RemoveAll<TimeProvider>();
            services.RemoveAll<IUnitOfWork>();
            services.RemoveAll<IEquipmentRepository>();

            services.AddDbContext<EquipmentBorrowingDbContext>(options =>
                options.UseNpgsql(TestConnectionString));

            services.AddSingleton<TimeProvider>(new FixedTimeProvider(FixedDateD));
            services.AddSingleton(FaultControl);

            services.AddScoped<UnitOfWork>();
            services.AddScoped<IUnitOfWork>(sp =>
                new FaultInjectingUnitOfWork(
                    sp.GetRequiredService<UnitOfWork>(),
                    sp.GetRequiredService<EquipmentBorrowingDbContext>(),
                    sp.GetRequiredService<TestFaultControl>()));

            services.AddScoped<EfEquipmentRepository>();
            services.AddScoped<IEquipmentRepository>(sp =>
                new FaultInjectingEquipmentRepository(
                    sp.GetRequiredService<EfEquipmentRepository>(),
                    sp.GetRequiredService<TestFaultControl>()));
        });
    }

    public async Task InitializeAsync()
    {
        await using var context = CreateFreshDbContext();
        await context.Database.MigrateAsync();
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
    }

    public EquipmentBorrowingDbContext CreateFreshDbContext()
    {
        var options = new DbContextOptionsBuilder<EquipmentBorrowingDbContext>()
            .UseNpgsql(TestConnectionString)
            .Options;
        return new EquipmentBorrowingDbContext(options);
    }

    public async Task<NpgsqlConnection> OpenFreshNpgsqlConnectionAsync()
    {
        var conn = new NpgsqlConnection(TestConnectionString);
        await conn.OpenAsync();
        return conn;
    }

    public async Task ClearDatabaseAsync()
    {
        FaultControl.Reset();
        await using var context = CreateFreshDbContext();
        await context.Database.ExecuteSqlRawAsync(
            """TRUNCATE TABLE "Borrowings", "Equipment", "Students" RESTART IDENTITY CASCADE;""");
    }

    public async Task<ControlledDatasetIds> ResetControlledDatasetAsync()
    {
        await ClearDatabaseAsync();

        await using var context = CreateFreshDbContext();

        var s1 = new Student(0, "ST-100", "Ada Cruz", "ada@example.edu", isAllowedToBorrow: true, maximumActiveBorrowings: 3);
        var s2 = new Student(0, "ST-200", "Ben Diaz", null, isAllowedToBorrow: false, maximumActiveBorrowings: 3);
        var s3 = new Student(0, "ST-300", "Cara Lim", "cara@example.edu", isAllowedToBorrow: true, maximumActiveBorrowings: 3);
        var s4 = new Student(0, "ST-400", "Dani Ong", null, isAllowedToBorrow: true, maximumActiveBorrowings: 3);

        await context.Students.AddRangeAsync([s1, s2, s3, s4]);
        await context.SaveChangesAsync();

        var e1 = new Equipment(0, "EQ-001", "Camera", "Digital DSLR Camera", isAvailable: false);
        var e2 = new Equipment(0, "EQ-002", "Laptop", "High Performance Laptop", isAvailable: true);
        var e3 = new Equipment(0, "EQ-003", "Projector", "HDMI Portable Projector", isAvailable: true);
        var e4 = new Equipment(0, "EQ-004", "Tablet", "Drawing Graphics Tablet", isAvailable: false);
        var e5 = new Equipment(0, "EQ-005", "Microphone", "Wireless Lavalier Mic", isAvailable: false);
        var e6 = new Equipment(0, "EQ-006", "Tripod", "Heavy-Duty Camera Tripod", isAvailable: true);
        var e7 = new Equipment(0, "EQ-007", "Speaker", "Bluetooth PA Speaker", isAvailable: true);

        await context.Equipment.AddRangeAsync([e1, e2, e3, e4, e5, e6, e7]);
        await context.SaveChangesAsync();

        DateOnly d = FixedDateD; // 2026-11-10
        var b1 = new Borrowing(0, s1.Id, e1.Id, d.AddDays(-9), d.AddDays(-1)); // 2026-11-01 -> 2026-11-09
        var b2 = new Borrowing(0, s1.Id, e3.Id, d.AddDays(-8), d.AddDays(2));  // 2026-11-02 -> 2026-11-12, returned 2026-11-08
        b2.MarkReturned(d.AddDays(-2));
        var b3 = new Borrowing(0, s3.Id, e4.Id, d.AddDays(-7), d.AddDays(2));  // 2026-11-03 -> 2026-11-12
        var b4 = new Borrowing(0, s3.Id, e5.Id, d.AddDays(-7), d.AddDays(2));  // 2026-11-03 -> 2026-11-12

        await context.Borrowings.AddRangeAsync([b1, b2, b3, b4]);
        await context.SaveChangesAsync();

        return new ControlledDatasetIds(
            s1.Id, s2.Id, s3.Id, s4.Id,
            e1.Id, e2.Id, e3.Id, e4.Id, e5.Id, e6.Id, e7.Id,
            b1.Id, b2.Id, b3.Id, b4.Id,
            d);
    }

    private sealed class FaultInjectingUnitOfWork : IUnitOfWork
    {
        private readonly UnitOfWork _inner;
        private readonly EquipmentBorrowingDbContext _context;
        private readonly TestFaultControl _fault;

        public FaultInjectingUnitOfWork(UnitOfWork inner, EquipmentBorrowingDbContext context, TestFaultControl fault)
        {
            _inner = inner;
            _context = context;
            _fault = fault;
        }

        public Task BeginTransactionAsync(CancellationToken cancellationToken = default)
            => _inner.BeginTransactionAsync(cancellationToken);

        public async Task CommitAsync(CancellationToken cancellationToken = default)
        {
            if (_fault.ThrowBeforeCommit)
            {
                _fault.ObservedUncommittedBorrowingsInTransaction = await _context.Borrowings.CountAsync(cancellationToken);
                _fault.FaultReachedAfterWrite = true;
                _fault.ThrowBeforeCommit = false;
                throw new InvalidOperationException("Simulated PostgreSQL failure after uncommitted writes inside transaction.");
            }

            await _inner.CommitAsync(cancellationToken);
        }

        public Task RollbackAsync(CancellationToken cancellationToken = default)
            => _inner.RollbackAsync(cancellationToken);
    }

    private sealed class FaultInjectingEquipmentRepository : IEquipmentRepository
    {
        private readonly EfEquipmentRepository _inner;
        private readonly TestFaultControl _fault;

        public FaultInjectingEquipmentRepository(EfEquipmentRepository inner, TestFaultControl fault)
        {
            _inner = inner;
            _fault = fault;
        }

        public Task<Equipment?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
            => _inner.GetByIdAsync(id, cancellationToken);

        public Task<Equipment?> GetByAssetTagAsync(string assetTag, CancellationToken cancellationToken = default)
            => _inner.GetByAssetTagAsync(assetTag, cancellationToken);

        public Task<IReadOnlyList<Equipment>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            if (_fault.ThrowOnNextEquipmentRead)
            {
                _fault.ThrowOnNextEquipmentRead = false;
                throw new InvalidOperationException("Simulated database connectivity failure.");
            }

            return _inner.GetAllAsync(cancellationToken);
        }

        public Task<IReadOnlyList<Equipment>> GetAvailableAsync(CancellationToken cancellationToken = default)
            => _inner.GetAvailableAsync(cancellationToken);

        public Task AddAsync(Equipment equipment, CancellationToken cancellationToken = default)
            => _inner.AddAsync(equipment, cancellationToken);

        public Task UpdateAsync(Equipment equipment, CancellationToken cancellationToken = default)
            => _inner.UpdateAsync(equipment, cancellationToken);
    }
}

using Evently.Common.Application.MultiTenancy;
using Evently.Common.Domain.MultiTenancy;
using Evently.Common.Infrastructure.MultiTenancy;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Evently.Common.UnitTests.MultiTenancy;

public sealed class TenantSaveChangesInterceptorTests
{
    private sealed class TestTenantEntity : ITenantScoped
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public string Name { get; set; } = string.Empty;

        public string TenantId { get; private set; } = string.Empty;

        public void AssignTenant(string tenantId) => TenantId = tenantId;
    }

    private sealed class TestTenantDbContext(DbContextOptions<TestTenantDbContext> options)
        : DbContext(options)
    {
        public DbSet<TestTenantEntity> Items => Set<TestTenantEntity>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<TestTenantEntity>(builder =>
            {
                builder.HasKey(item => item.Id);
                builder.Property(item => item.TenantId).HasMaxLength(128);
            });
        }
    }

    [Fact]
    public async Task SavingChangesAsync_ShouldDoNothing_WhenDisabled()
    {
        var tenantContext = new AsyncLocalTenantContext();
        using IDisposable scope = tenantContext.SetTenant("tenant-alpha");
        var interceptor = new TenantSaveChangesInterceptor(
            tenantContext,
            Options.Create(new TenantOptions { Enabled = false }));

        await using TestTenantDbContext dbContext = CreateDbContext();
        var entity = new TestTenantEntity { Name = "Sample" };
        dbContext.Items.Add(entity);

        await interceptor.SavingChangesAsync(CreateEventData(dbContext), default);

        entity.TenantId.Should().BeEmpty();
    }

    [Fact]
    public async Task SavingChangesAsync_ShouldStampTenantIdOnAddedEntity_WhenEnabled()
    {
        var tenantContext = new AsyncLocalTenantContext();
        using IDisposable scope = tenantContext.SetTenant("tenant-alpha");
        var interceptor = new TenantSaveChangesInterceptor(
            tenantContext,
            Options.Create(new TenantOptions { Enabled = true }));

        await using TestTenantDbContext dbContext = CreateDbContext();
        var entity = new TestTenantEntity { Name = "Sample" };
        dbContext.Items.Add(entity);

        await interceptor.SavingChangesAsync(CreateEventData(dbContext), default);

        entity.TenantId.Should().Be("tenant-alpha");
    }

    [Fact]
    public void SavingChanges_ShouldStampTenantIdSynchronously_WhenEnabled()
    {
        var tenantContext = new AsyncLocalTenantContext();
        using IDisposable scope = tenantContext.SetTenant("tenant-sync");
        var interceptor = new TenantSaveChangesInterceptor(
            tenantContext,
            Options.Create(new TenantOptions { Enabled = true }));

        using TestTenantDbContext dbContext = CreateDbContext();
        var entity = new TestTenantEntity { Name = "Sync Sample" };
        dbContext.Items.Add(entity);

        interceptor.SavingChanges(CreateEventData(dbContext), default);

        entity.TenantId.Should().Be("tenant-sync");
    }

    [Fact]
    public async Task SavingChangesAsync_ShouldThrow_WhenAddingWithoutActiveTenant()
    {
        var tenantContext = new AsyncLocalTenantContext();
        var interceptor = new TenantSaveChangesInterceptor(
            tenantContext,
            Options.Create(new TenantOptions { Enabled = true }));

        await using TestTenantDbContext dbContext = CreateDbContext();
        dbContext.Items.Add(new TestTenantEntity { Name = "Orphan" });

        Func<Task> act = async () => await interceptor.SavingChangesAsync(CreateEventData(dbContext), default);

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*without an active tenant context*");
    }

    [Fact]
    public async Task SavingChangesAsync_ShouldThrow_WhenAddingEntityForDifferentTenant()
    {
        var tenantContext = new AsyncLocalTenantContext();
        using IDisposable scope = tenantContext.SetTenant("tenant-alpha");
        var interceptor = new TenantSaveChangesInterceptor(
            tenantContext,
            Options.Create(new TenantOptions { Enabled = true }));

        await using TestTenantDbContext dbContext = CreateDbContext();
        var entity = new TestTenantEntity { Name = "Foreign" };
        entity.AssignTenant("tenant-beta");
        dbContext.Items.Add(entity);

        Func<Task> act = async () => await interceptor.SavingChangesAsync(CreateEventData(dbContext), default);

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*Cross-tenant insert blocked*");
    }

    [Fact]
    public async Task SavingChangesAsync_ShouldAllowModificationForMatchingTenant_AndProtectTenantColumn()
    {
        var tenantContext = new AsyncLocalTenantContext();
        using IDisposable scope = tenantContext.SetTenant("tenant-alpha");
        var interceptor = new TenantSaveChangesInterceptor(
            tenantContext,
            Options.Create(new TenantOptions { Enabled = true }));

        await using TestTenantDbContext dbContext = CreateDbContext();
        var entity = new TestTenantEntity { Name = "Original" };
        entity.AssignTenant("tenant-alpha");
        dbContext.Attach(entity);
        entity.Name = "Updated";
        dbContext.Entry(entity).State = EntityState.Modified;

        await interceptor.SavingChangesAsync(CreateEventData(dbContext), default);

        dbContext.Entry(entity).Property(nameof(ITenantScoped.TenantId)).IsModified.Should().BeFalse();
    }

    [Fact]
    public async Task SavingChangesAsync_ShouldThrow_WhenReassigningTenantIdOnModifiedEntity()
    {
        var tenantContext = new AsyncLocalTenantContext();
        using IDisposable scope = tenantContext.SetTenant("tenant-beta");
        var interceptor = new TenantSaveChangesInterceptor(
            tenantContext,
            Options.Create(new TenantOptions { Enabled = true }));

        await using TestTenantDbContext dbContext = CreateDbContext();
        var entity = new TestTenantEntity { Name = "Original" };
        entity.AssignTenant("tenant-alpha");
        dbContext.Attach(entity);
        entity.AssignTenant("tenant-beta");
        dbContext.Entry(entity).State = EntityState.Modified;

        Func<Task> act = async () => await interceptor.SavingChangesAsync(CreateEventData(dbContext), default);

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*Cannot reassign TenantId*");
    }

    [Fact]
    public async Task SavingChangesAsync_ShouldThrow_WhenModifyingEntityOfAnotherTenant()
    {
        var tenantContext = new AsyncLocalTenantContext();
        using IDisposable scope = tenantContext.SetTenant("tenant-beta");
        var interceptor = new TenantSaveChangesInterceptor(
            tenantContext,
            Options.Create(new TenantOptions { Enabled = true }));

        await using TestTenantDbContext dbContext = CreateDbContext();
        var entity = new TestTenantEntity { Name = "Original" };
        entity.AssignTenant("tenant-alpha");
        dbContext.Attach(entity);
        entity.Name = "Tampered";
        dbContext.Entry(entity).State = EntityState.Modified;

        Func<Task> act = async () => await interceptor.SavingChangesAsync(CreateEventData(dbContext), default);

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*Cross-tenant modification blocked*");
    }

    [Fact]
    public async Task SavingChangesAsync_ShouldThrow_WhenDeletingEntityOfAnotherTenant()
    {
        var tenantContext = new AsyncLocalTenantContext();
        using IDisposable scope = tenantContext.SetTenant("tenant-beta");
        var interceptor = new TenantSaveChangesInterceptor(
            tenantContext,
            Options.Create(new TenantOptions { Enabled = true }));

        await using TestTenantDbContext dbContext = CreateDbContext();
        var entity = new TestTenantEntity { Name = "Protected" };
        entity.AssignTenant("tenant-alpha");
        dbContext.Attach(entity);
        dbContext.Items.Remove(entity);

        Func<Task> act = async () => await interceptor.SavingChangesAsync(CreateEventData(dbContext), default);

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*Cross-tenant deletion blocked*");
    }

    private static TestTenantDbContext CreateDbContext()
    {
        DbContextOptions<TestTenantDbContext> options = new DbContextOptionsBuilder<TestTenantDbContext>()
            .UseNpgsql("Host=localhost;Database=evently_unit_test;Username=test;Password=test")
            .Options;

        return new TestTenantDbContext(options);
    }

    private static DbContextEventData CreateEventData(DbContext dbContext)
    {
        ILoggingOptions loggingOptions = Substitute.For<ILoggingOptions>();
        loggingOptions.WarningsConfiguration.Returns(new WarningsConfiguration());

        var eventDefinition = new EventDefinition(
            loggingOptions,
            new EventId(1, "SavingChanges"),
            LogLevel.Debug,
            "SavingChanges",
            _ => (_, _) =>
            {
                // No-op logger delegate for unit tests.
            });

        return new DbContextEventData(
            eventDefinition,
            (_, _) => string.Empty,
            dbContext);
    }
}

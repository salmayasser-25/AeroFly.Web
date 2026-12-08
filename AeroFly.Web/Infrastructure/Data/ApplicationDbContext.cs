using System.Linq.Expressions;
using AeroFly.Web.Domain.Common;
using AeroFly.Web.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace AeroFly.Web.Infrastructure.Data;

public class ApplicationDbContext : DbContext
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();
    public DbSet<Admin> Admins => Set<Admin>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<RewardAccount> RewardAccounts => Set<RewardAccount>();
    public DbSet<PointsTransaction> PointsTransactions => Set<PointsTransaction>();
    public DbSet<Airport> Airports => Set<Airport>();
    public DbSet<Flight> Flights => Set<Flight>();
    public DbSet<SeatClass> SeatClasses => Set<SeatClass>();
    public DbSet<FlightSeatClass> FlightSeatClasses => Set<FlightSeatClass>();
    public DbSet<FlightSeat> FlightSeats => Set<FlightSeat>();
    public DbSet<PriceRule> PriceRules => Set<PriceRule>();
    public DbSet<FlightRule> FlightRules => Set<FlightRule>();
    public DbSet<SavedTraveler> SavedTravelers => Set<SavedTraveler>();
    public DbSet<Booking> Bookings => Set<Booking>();
    public DbSet<Passenger> Passengers => Set<Passenger>();
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<Refund> Refunds => Set<Refund>();
    public DbSet<Coupon> Coupons => Set<Coupon>();
    public DbSet<CouponUsage> CouponUsages => Set<CouponUsage>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<PaymentIdempotencyRecord> PaymentIdempotencyRecords => Set<PaymentIdempotencyRecord>();
    public DbSet<ProcessedWebhookEvent> ProcessedWebhookEvents => Set<ProcessedWebhookEvent>();
    public DbSet<CurrencyRate> CurrencyRates => Set<CurrencyRate>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Global Soft-Delete Query Filters for all ISoftDeletable entities
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (typeof(ISoftDeletable).IsAssignableFrom(entityType.ClrType))
            {
                var parameter = Expression.Parameter(entityType.ClrType, "e");
                var prop = Expression.Property(parameter, nameof(ISoftDeletable.IsDeleted));
                var condition = Expression.Equal(prop, Expression.Constant(false));
                var lambda = Expression.Lambda(condition, parameter);
                modelBuilder.Entity(entityType.ClrType).HasQueryFilter(lambda);
            }
        }

        // Composite Keys
        modelBuilder.Entity<FlightSeatClass>()
            .HasKey(f => new { f.FlightId, f.ClassId });

        modelBuilder.Entity<FlightRule>()
            .HasKey(f => new { f.FlightId, f.RuleId });

        // Unique Indexes (Security, Idempotency & Data Integrity)
        modelBuilder.Entity<User>()
            .HasIndex(u => u.Email)
            .IsUnique()
            .HasFilter("[IsDeleted] = 0");

        modelBuilder.Entity<Airport>()
            .HasIndex(a => a.IataCode)
            .IsUnique()
            .HasFilter("[IsDeleted] = 0");

        modelBuilder.Entity<Coupon>()
            .HasIndex(c => c.Code)
            .IsUnique()
            .HasFilter("[IsDeleted] = 0");

        modelBuilder.Entity<FlightSeat>()
            .HasIndex(s => new { s.FlightId, s.SeatNumber })
            .IsUnique()
            .HasFilter("[IsDeleted] = 0");

        modelBuilder.Entity<RefreshToken>()
            .HasIndex(r => r.TokenHash)
            .IsUnique();

        modelBuilder.Entity<PaymentIdempotencyRecord>()
            .HasIndex(r => r.IdempotencyKey)
            .IsUnique();

        modelBuilder.Entity<ProcessedWebhookEvent>()
            .HasIndex(w => w.StripeEventId)
            .IsUnique();

        modelBuilder.Entity<Payment>()
            .HasIndex(p => p.StripePaymentIntentId)
            .IsUnique()
            .HasFilter("[StripePaymentIntentId] IS NOT NULL");

        // Relationships
        modelBuilder.Entity<Flight>()
            .HasOne(f => f.DepartureAirport)
            .WithMany(a => a.DepartureFlights)
            .HasForeignKey(f => f.DepartureAirportId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Flight>()
            .HasOne(f => f.ArrivalAirport)
            .WithMany(a => a.ArrivalFlights)
            .HasForeignKey(f => f.ArrivalAirportId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<FlightSeat>()
            .HasOne(s => s.Flight)
            .WithMany(f => f.FlightSeats)
            .HasForeignKey(s => s.FlightId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<FlightSeat>()
            .HasOne(s => s.SeatClass)
            .WithMany()
            .HasForeignKey(s => s.ClassId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Passenger>()
            .HasOne(p => p.FlightSeatClass)
            .WithMany(f => f.Passengers)
            .HasForeignKey(p => new { p.FlightId, p.ClassId })
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Passenger>()
            .HasOne(p => p.FlightSeat)
            .WithOne(s => s.Passenger)
            .HasForeignKey<Passenger>(p => p.FlightSeatId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Admin>()
            .HasOne(a => a.User)
            .WithOne(u => u.Admin)
            .HasForeignKey<Admin>(a => a.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<RewardAccount>()
            .HasOne(r => r.User)
            .WithOne(u => u.RewardAccount)
            .HasForeignKey<RewardAccount>(r => r.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<PointsTransaction>()
            .HasOne(t => t.RewardAccount)
            .WithMany(r => r.Transactions)
            .HasForeignKey(t => t.AccountId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Ticket>()
            .HasOne(t => t.Booking)
            .WithMany(b => b.Tickets)
            .HasForeignKey(t => t.BookingId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Ticket>()
            .HasOne(t => t.Passenger)
            .WithOne(p => p.Ticket)
            .HasForeignKey<Ticket>(t => t.PassengerId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Booking>()
            .HasOne(b => b.Flight)
            .WithMany()
            .HasForeignKey(b => b.FlightId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Booking>()
            .HasOne(b => b.User)
            .WithMany(u => u.Bookings)
            .HasForeignKey(b => b.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Booking>()
            .HasOne(b => b.Coupon)
            .WithMany()
            .HasForeignKey(b => b.CouponId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Refund>()
            .HasOne(r => r.Booking)
            .WithMany(b => b.Refunds)
            .HasForeignKey(r => r.BookingId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Refund>()
            .HasOne(r => r.Payment)
            .WithMany(p => p.Refunds)
            .HasForeignKey(r => r.PaymentId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<SavedTraveler>()
            .HasOne(st => st.User)
            .WithMany(u => u.SavedTravelers)
            .HasForeignKey(st => st.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<RefreshToken>()
            .HasOne(rt => rt.User)
            .WithMany(u => u.RefreshTokens)
            .HasForeignKey(rt => rt.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<CouponUsage>()
            .HasOne(cu => cu.Coupon)
            .WithMany(c => c.Usages)
            .HasForeignKey(cu => cu.CouponId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<CouponUsage>()
            .HasOne(cu => cu.User)
            .WithMany(u => u.CouponUsages)
            .HasForeignKey(cu => cu.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<CouponUsage>()
            .HasOne(cu => cu.Booking)
            .WithMany()
            .HasForeignKey(cu => cu.BookingId)
            .OnDelete(DeleteBehavior.Restrict);

        // Decimal Precisions
        modelBuilder.Entity<Flight>().Property(f => f.BasePrice).HasPrecision(10, 2);
        modelBuilder.Entity<FlightSeatClass>().Property(f => f.FinalPrice).HasPrecision(10, 2);
        modelBuilder.Entity<Booking>().Property(b => b.SubtotalPrice).HasPrecision(10, 2);
        modelBuilder.Entity<Booking>().Property(b => b.CouponDiscountAmount).HasPrecision(10, 2);
        modelBuilder.Entity<Booking>().Property(b => b.PointsDiscountAmount).HasPrecision(10, 2);
        modelBuilder.Entity<Booking>().Property(b => b.TotalPrice).HasPrecision(10, 2);
        modelBuilder.Entity<Booking>().Property(b => b.ExchangeRateSnapshot).HasPrecision(18, 6);
        modelBuilder.Entity<Payment>().Property(p => p.Amount).HasPrecision(10, 2);
        modelBuilder.Entity<Refund>().Property(r => r.Amount).HasPrecision(10, 2);
        modelBuilder.Entity<Coupon>().Property(c => c.DiscountValue).HasPrecision(10, 2);
        modelBuilder.Entity<Coupon>().Property(c => c.MinSpend).HasPrecision(10, 2);
        modelBuilder.Entity<Coupon>().Property(c => c.MaxDiscountAmount).HasPrecision(10, 2);
        modelBuilder.Entity<PriceRule>().Property(p => p.Multiplier).HasPrecision(5, 2);
        modelBuilder.Entity<SeatClass>().Property(s => s.ClassMultiplier).HasPrecision(5, 2);
        modelBuilder.Entity<CurrencyRate>().Property(c => c.RateFromUsd).HasPrecision(18, 6);

        // Enum string conversions for readable SQL storage
        modelBuilder.Entity<User>().Property(u => u.Role).HasConversion<string>().HasMaxLength(20);
        modelBuilder.Entity<Flight>().Property(f => f.Status).HasConversion<string>().HasMaxLength(20);
        modelBuilder.Entity<Booking>().Property(b => b.Status).HasConversion<string>().HasMaxLength(20);
        modelBuilder.Entity<Payment>().Property(p => p.PayMethod).HasConversion<string>().HasMaxLength(20);
        modelBuilder.Entity<Payment>().Property(p => p.PayStatus).HasConversion<string>().HasMaxLength(20);
        modelBuilder.Entity<Refund>().Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
        modelBuilder.Entity<FlightSeat>().Property(s => s.Status).HasConversion<string>().HasMaxLength(20);
        modelBuilder.Entity<Coupon>().Property(c => c.DiscountType).HasConversion<string>().HasMaxLength(20);
        modelBuilder.Entity<PointsTransaction>().Property(p => p.Type).HasConversion<string>().HasMaxLength(20);
    }

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var nowUtc = DateTime.UtcNow;

        foreach (var entry in ChangeTracker.Entries<IAuditableEntity>())
        {
            if (entry.State == EntityState.Added)
            {
                entry.Entity.CreatedAtUtc = nowUtc;
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAtUtc = nowUtc;
            }
        }

        // Convert physical Delete() calls on ISoftDeletable entities into Soft Deletes
        foreach (var entry in ChangeTracker.Entries<ISoftDeletable>())
        {
            if (entry.State == EntityState.Deleted)
            {
                entry.State = EntityState.Modified;
                entry.Entity.IsDeleted = true;
                entry.Entity.DeletedAtUtc = nowUtc;
            }
        }

        return await base.SaveChangesAsync(cancellationToken);
    }
}

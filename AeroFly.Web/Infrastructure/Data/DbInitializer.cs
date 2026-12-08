using AeroFly.Web.Application.Common;
using AeroFly.Web.Domain.Entities;
using AeroFly.Web.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AeroFly.Web.Infrastructure.Data;

public static class DbInitializer
{
    public static async Task InitializeAsync(IServiceProvider serviceProvider)
    {
        using var scope = serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var passwordHasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();

        await context.Database.MigrateAsync();

        var nowUtc = DateTime.UtcNow;

        // 1. SEED SUPERADMIN USER (BCrypt + UTC)
        if (!await context.Users.IgnoreQueryFilters().AnyAsync(u => u.Email == "admin@aerofly.com"))
        {
            var adminUser = new User
            {
                FName = "Admin",
                LName = "AeroFly",
                Email = "admin@aerofly.com",
                PasswordHash = passwordHasher.Hash("Admin@123!"),
                PhoneNumber = "+12025550100",
                DateOfBirth = new DateOnly(1990, 1, 15),
                PreferredCurrency = "USD",
                Role = UserRole.SuperAdmin,
                EmailConfirmed = true,
                OtpVerified = true,
                AccessFailedCount = 0,
                CreatedAtUtc = nowUtc
            };

            context.Users.Add(adminUser);
            await context.SaveChangesAsync();

            context.Admins.Add(new Admin
            {
                UserId = adminUser.UserId,
                AdminLevel = "SuperAdmin",
                Permissions = "All"
            });

            context.RewardAccounts.Add(new RewardAccount
            {
                UserId = adminUser.UserId,
                PointsBalance = 1000
            });

            await context.SaveChangesAsync();
        }

        // 2. SEED AGENT USER
        if (!await context.Users.IgnoreQueryFilters().AnyAsync(u => u.Email == "agent@aerofly.com"))
        {
            var agentUser = new User
            {
                FName = "Sarah",
                LName = "Agent",
                Email = "agent@aerofly.com",
                PasswordHash = passwordHasher.Hash("Agent@123!"),
                PhoneNumber = "+12025550101",
                DateOfBirth = new DateOnly(1992, 5, 20),
                PreferredCurrency = "USD",
                Role = UserRole.Agent,
                EmailConfirmed = true,
                OtpVerified = true,
                CreatedAtUtc = nowUtc
            };

            context.Users.Add(agentUser);
            await context.SaveChangesAsync();

            context.RewardAccounts.Add(new RewardAccount
            {
                UserId = agentUser.UserId,
                PointsBalance = 250
            });
            await context.SaveChangesAsync();
        }

        // 3. SEED SAMPLE CUSTOMER
        if (!await context.Users.IgnoreQueryFilters().AnyAsync(u => u.Email == "john@example.com"))
        {
            var customerUser = new User
            {
                FName = "John",
                LName = "Doe",
                Email = "john@example.com",
                PasswordHash = passwordHasher.Hash("John@123!"),
                PhoneNumber = "+12025550102",
                DateOfBirth = new DateOnly(1988, 9, 10),
                PreferredCurrency = "USD",
                Role = UserRole.Customer,
                EmailConfirmed = true,
                OtpVerified = true,
                CreatedAtUtc = nowUtc
            };

            context.Users.Add(customerUser);
            await context.SaveChangesAsync();

            context.RewardAccounts.Add(new RewardAccount
            {
                UserId = customerUser.UserId,
                PointsBalance = 500
            });
            await context.SaveChangesAsync();
        }

        // 4. SEED CURRENCY RATES (USD BASE)
        if (!await context.CurrencyRates.AnyAsync())
        {
            await context.CurrencyRates.AddRangeAsync(
                new CurrencyRate { CurrencyCode = "USD", RateFromUsd = 1.000000m, UpdatedAtUtc = nowUtc },
                new CurrencyRate { CurrencyCode = "EUR", RateFromUsd = 0.920000m, UpdatedAtUtc = nowUtc },
                new CurrencyRate { CurrencyCode = "GBP", RateFromUsd = 0.790000m, UpdatedAtUtc = nowUtc },
                new CurrencyRate { CurrencyCode = "AED", RateFromUsd = 3.672500m, UpdatedAtUtc = nowUtc },
                new CurrencyRate { CurrencyCode = "EGP", RateFromUsd = 49.500000m, UpdatedAtUtc = nowUtc }
            );
            await context.SaveChangesAsync();
        }

        // 5. SEED AIRPORTS
        if (!await context.Airports.AnyAsync())
        {
            var airports = new List<Airport>
            {
                new() { Name = "Cairo International Airport", City = "Cairo", Country = "Egypt", IataCode = "CAI", Latitude = 30.1219, Longitude = 31.4056 },
                new() { Name = "Dubai International Airport", City = "Dubai", Country = "UAE", IataCode = "DXB", Latitude = 25.2532, Longitude = 55.3657 },
                new() { Name = "London Heathrow Airport", City = "London", Country = "UK", IataCode = "LHR", Latitude = 51.4700, Longitude = -0.4543 },
                new() { Name = "John F. Kennedy Airport", City = "New York", Country = "USA", IataCode = "JFK", Latitude = 40.6413, Longitude = -73.7781 },
                new() { Name = "Paris Charles de Gaulle", City = "Paris", Country = "France", IataCode = "CDG", Latitude = 49.0097, Longitude = 2.5479 },
                new() { Name = "Tokyo Haneda Airport", City = "Tokyo", Country = "Japan", IataCode = "HND", Latitude = 35.5494, Longitude = 139.7798 },
                new() { Name = "Rome Fiumicino Airport", City = "Rome", Country = "Italy", IataCode = "FCO", Latitude = 41.8003, Longitude = 12.2389 },
                new() { Name = "Singapore Changi Airport", City = "Singapore", Country = "Singapore", IataCode = "SIN", Latitude = 1.3644, Longitude = 103.9915 },
                new() { Name = "Istanbul Airport", City = "Istanbul", Country = "Turkey", IataCode = "IST", Latitude = 41.2600, Longitude = 28.7420 },
                new() { Name = "Frankfurt Airport", City = "Frankfurt", Country = "Germany", IataCode = "FRA", Latitude = 50.1109, Longitude = 8.6821 },
                new() { Name = "Amsterdam Schiphol", City = "Amsterdam", Country = "Netherlands", IataCode = "AMS", Latitude = 52.3105, Longitude = 4.7683 },
                new() { Name = "Barcelona Airport", City = "Barcelona", Country = "Spain", IataCode = "BCN", Latitude = 41.2974, Longitude = 2.0833 }
            };

            await context.Airports.AddRangeAsync(airports);
            await context.SaveChangesAsync();
        }

        // 6. SEED SEAT CLASSES
        if (!await context.SeatClasses.AnyAsync())
        {
            await context.SeatClasses.AddRangeAsync(
                new SeatClass { ClassName = "Economy", ClassMultiplier = 1.0m },
                new SeatClass { ClassName = "Business", ClassMultiplier = 2.5m },
                new SeatClass { ClassName = "First Class", ClassMultiplier = 4.0m }
            );
            await context.SaveChangesAsync();
        }

        // 7. SEED FLIGHTS + SEAT CLASSES + SEAT MAPS (UTC)
        if (!await context.Flights.AnyAsync())
        {
            var airports = await context.Airports.ToDictionaryAsync(a => a.IataCode);
            var flights = new List<Flight>
            {
                new() { FlightNum = "AF101", DepartureAirportId = airports["CAI"].AirportId, ArrivalAirportId = airports["DXB"].AirportId, DepartureTimeUtc = nowUtc.AddDays(1).AddHours(8), ArrivalTimeUtc = nowUtc.AddDays(1).AddHours(12), BasePrice = 350m, AvailableSeats = 60, Status = FlightStatus.Scheduled },
                new() { FlightNum = "AF202", DepartureAirportId = airports["DXB"].AirportId, ArrivalAirportId = airports["LHR"].AirportId, DepartureTimeUtc = nowUtc.AddDays(2).AddHours(10), ArrivalTimeUtc = nowUtc.AddDays(2).AddHours(14), BasePrice = 450m, AvailableSeats = 60, Status = FlightStatus.Scheduled },
                new() { FlightNum = "AF303", DepartureAirportId = airports["LHR"].AirportId, ArrivalAirportId = airports["JFK"].AirportId, DepartureTimeUtc = nowUtc.AddDays(3).AddHours(9), ArrivalTimeUtc = nowUtc.AddDays(3).AddHours(13), BasePrice = 550m, AvailableSeats = 60, Status = FlightStatus.Scheduled },
                new() { FlightNum = "AF404", DepartureAirportId = airports["JFK"].AirportId, ArrivalAirportId = airports["CDG"].AirportId, DepartureTimeUtc = nowUtc.AddDays(4).AddHours(7), ArrivalTimeUtc = nowUtc.AddDays(4).AddHours(11), BasePrice = 500m, AvailableSeats = 60, Status = FlightStatus.Scheduled },
                new() { FlightNum = "AF505", DepartureAirportId = airports["CDG"].AirportId, ArrivalAirportId = airports["HND"].AirportId, DepartureTimeUtc = nowUtc.AddDays(5).AddHours(6), ArrivalTimeUtc = nowUtc.AddDays(5).AddHours(14), BasePrice = 800m, AvailableSeats = 60, Status = FlightStatus.Scheduled }
            };

            await context.Flights.AddRangeAsync(flights);
            await context.SaveChangesAsync();

            var seatClasses = await context.SeatClasses.OrderBy(s => s.ClassId).ToListAsync();
            var flightSeatClasses = new List<FlightSeatClass>();
            var flightSeats = new List<FlightSeat>();
            string[] letters = { "A", "B", "C", "D", "E", "F" };

            foreach (var flight in flights)
            {
                foreach (var sc in seatClasses)
                {
                    flightSeatClasses.Add(new FlightSeatClass
                    {
                        FlightId = flight.FlightId,
                        ClassId = sc.ClassId,
                        AvailableSeats = 20,
                        FinalPrice = decimal.Round(flight.BasePrice * sc.ClassMultiplier, 2, MidpointRounding.AwayFromZero)
                    });
                }

                // Generate 10 rows x 6 seats = 60 physical seats (Rows 1-2 First, 3-5 Business, 6-10 Economy)
                for (int row = 1; row <= 10; row++)
                {
                    var sc = row <= 2
                        ? seatClasses.First(s => s.ClassName == "First Class")
                        : row <= 5
                            ? seatClasses.First(s => s.ClassName == "Business")
                            : seatClasses.First(s => s.ClassName == "Economy");

                    // Adjust exact class capacity
                    foreach (var letter in letters)
                    {
                        flightSeats.Add(new FlightSeat
                        {
                            FlightId = flight.FlightId,
                            ClassId = sc.ClassId,
                            RowNumber = row,
                            SeatLetter = letter,
                            SeatNumber = $"{row}{letter}",
                            IsWindow = letter is "A" or "F",
                            IsAisle = letter is "C" or "D",
                            IsExitRow = row == 6,
                            Status = SeatStatus.Available
                        });
                    }
                }
            }

            // Reconcile class counts to match generated seat rows (12 First, 18 Business, 30 Economy = 60)
            foreach (var fsc in flightSeatClasses)
            {
                fsc.AvailableSeats = flightSeats.Count(s => s.FlightId == fsc.FlightId && s.ClassId == fsc.ClassId);
            }

            await context.FlightSeatClasses.AddRangeAsync(flightSeatClasses);
            await context.FlightSeats.AddRangeAsync(flightSeats);
            await context.SaveChangesAsync();
        }

        // 8. SEED COUPONS
        if (!await context.Coupons.AnyAsync())
        {
            await context.Coupons.AddRangeAsync(
                new Coupon
                {
                    Code = "WELCOME10",
                    DiscountType = CouponDiscountType.Percentage,
                    DiscountValue = 10m,
                    MinSpend = 100m,
                    MaxDiscountAmount = 150m,
                    MaxUses = 1000,
                    MaxUsesPerUser = 1,
                    ValidFromUtc = nowUtc.AddDays(-1),
                    ValidUntilUtc = nowUtc.AddYears(1),
                    IsActive = true
                },
                new Coupon
                {
                    Code = "FLY50",
                    DiscountType = CouponDiscountType.FixedAmount,
                    DiscountValue = 50m,
                    MinSpend = 300m,
                    MaxUses = 500,
                    MaxUsesPerUser = 2,
                    ValidFromUtc = nowUtc.AddDays(-1),
                    ValidUntilUtc = nowUtc.AddMonths(6),
                    IsActive = true
                }
            );
            await context.SaveChangesAsync();
        }
    }
}

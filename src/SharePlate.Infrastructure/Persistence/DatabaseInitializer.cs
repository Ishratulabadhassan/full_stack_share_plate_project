using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SharePlate.Application.Abstractions;
using SharePlate.Application.Matching;
using SharePlate.Domain;
using SharePlate.Domain.Entities;

namespace SharePlate.Infrastructure.Persistence;

/// <summary>Applies migrations on startup and seeds the admin account (and optional demo data).</summary>
public static class DatabaseInitializer
{
    public static async Task InitializeAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<AppDbContext>();
        var config = sp.GetRequiredService<IConfiguration>();
        var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger("DatabaseInitializer");

        if (!db.Database.IsRelational())
        {
            await db.Database.EnsureCreatedAsync(); // in-memory provider used by API tests
        }
        else if (db.Database.GetMigrations().Any())
        {
            await db.Database.MigrateAsync();
        }
        else
        {
            logger.LogWarning("No EF Core migrations found. Run: dotnet ef migrations add InitialCreate -p src/SharePlate.Infrastructure -s src/SharePlate.Api");
            await db.Database.EnsureCreatedAsync();
        }

        var clock = sp.GetRequiredService<IClock>();
        var hasher = sp.GetRequiredService<IPasswordHasher>();

        string? adminEmail = config["Seed:AdminEmail"];
        string? adminPassword = config["Seed:AdminPassword"];
        if (!string.IsNullOrWhiteSpace(adminEmail) && !string.IsNullOrWhiteSpace(adminPassword) &&
            !await db.Users.AnyAsync(u => u.Role == Role.Admin))
        {
            var admin = AppUser.Create("SharePlate Admin", adminEmail, Role.Admin, "Islamabad", 33.6844, 73.0479, null, clock.UtcNow);
            admin.SetPasswordHash(hasher.Hash(adminPassword));
            db.Users.Add(admin);
            await db.SaveChangesAsync();
            logger.LogInformation("Seeded admin {Email}", adminEmail);
        }

        if (config.GetValue<bool>("Seed:DemoData") && !await db.Organizations.AnyAsync())
            await SeedDemoAsync(db, hasher, clock, sp.GetRequiredService<KnowledgeService>());
    }

    /// <summary>Three verified NGOs and one donor around Islamabad/Rawalpindi, password "Demo@1234".</summary>
    private static async Task SeedDemoAsync(AppDbContext db, IPasswordHasher hasher, IClock clock, KnowledgeService knowledge)
    {
        var now = clock.UtcNow;
        var donor = AppUser.Create("Green Bowl Kitchen (demo)", "donor@demo.pk", Role.Donor, "Islamabad", 33.7104, 73.0563, "0300-0000000", now);
        donor.SetPasswordHash(hasher.Hash("Demo@1234"));
        db.Users.Add(donor);

        var ngos = new (string Email, string Name, double Lat, double Lng, double Cap, FoodType[] Types, int Start, int End, string City)[]
        {
            ("ngo1@demo.pk", "Hope Table Foundation", 33.6938, 73.0652, 120, new[] { FoodType.CookedMeal, FoodType.Bakery, FoodType.Produce }, 8, 22, "Islamabad"),
            ("ngo2@demo.pk", "Sabz Rahat Welfare", 33.6880, 73.0280, 60, new[] { FoodType.CookedMeal, FoodType.Packaged, FoodType.Dairy }, 0, 24, "Islamabad"),
            ("ngo3@demo.pk", "Pindi Community Kitchen", 33.5973, 73.0479, 200, new[] { FoodType.CookedMeal, FoodType.Produce, FoodType.Beverages }, 10, 20, "Rawalpindi")
        };

        foreach (var n in ngos)
        {
            var user = AppUser.Create(n.Name + " Admin", n.Email, Role.Ngo, n.City, n.Lat, n.Lng, null, now);
            user.SetPasswordHash(hasher.Hash("Demo@1234"));
            db.Users.Add(user);
            var org = Organization.Create(user.Id, n.Name, n.City, n.Lat, n.Lng, n.Cap, n.Types, n.Start, n.End, "Serves families and daily-wage workers.");
            org.Verify();
            db.Organizations.Add(org);
            await knowledge.IndexOrganizationAsync(org);
        }

        await db.SaveChangesAsync();
    }
}

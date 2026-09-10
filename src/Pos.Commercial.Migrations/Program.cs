using Microsoft.EntityFrameworkCore;
using Pos.Commercial.Infrastructure.Persistence;

var connectionString = Environment.GetEnvironmentVariable("POS_COMMERCIAL_DATABASE")
    ?? throw new InvalidOperationException("POS_COMMERCIAL_DATABASE is required.");
var options = new DbContextOptionsBuilder<CommercialDbContext>()
    .UseNpgsql(connectionString, npgsql => npgsql.MigrationsAssembly(typeof(CommercialDbContext).Assembly.FullName))
    .Options;
await using var db = new CommercialDbContext(options);
await db.Database.MigrateAsync();
Console.WriteLine("Commercial migrations applied.");

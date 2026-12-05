using System.Reflection;
using Microsoft.EntityFrameworkCore;

Console.WriteLine($"Runtime: {Environment.Version}");
var assembly = Assembly.Load("FluxIndex.Storage.PostgreSQL");
Console.WriteLine($"FluxIndex assembly: {assembly.FullName}");
foreach (var dependency in assembly.GetReferencedAssemblies().Where(x =>
             x.Name?.Contains("EntityFrameworkCore", StringComparison.Ordinal) == true ||
             x.Name?.Contains("Npgsql", StringComparison.Ordinal) == true))
{
    Console.WriteLine($"Referenced: {dependency}");
}
Console.WriteLine($"Exported types loaded: {assembly.GetExportedTypes().Length}");
var options = new DbContextOptionsBuilder<ProbeContext>()
    .UseNpgsql("Host=127.0.0.1;Database=compatibility_probe;Username=probe;Password=not-used")
    .Options;
using var context = new ProbeContext(options);
Console.WriteLine($"EF provider: {context.Database.ProviderName}");
Console.WriteLine($"EF model entities: {context.Model.GetEntityTypes().Count()}");
Console.WriteLine("This spike does not connect to a database or prove FluxIndex retrieval behavior.");

sealed class ProbeContext(DbContextOptions<ProbeContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<ProbeRow>().HasKey(x => x.Id);
}
sealed class ProbeRow
{
    public Guid Id { get; set; }
}

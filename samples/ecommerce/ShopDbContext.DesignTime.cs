using Microsoft.EntityFrameworkCore;

namespace Acme.Shop.Domain;

// Hand-written companion to the generated ShopDbContext. The generator emits the
// partial hook declaration; this file supplies the relational provider used by
// `dotnet ef` (via ShopDbContextFactory) and by parameterless construction.
public partial class ShopDbContext
{
    partial void OnConfiguringPartial(DbContextOptionsBuilder optionsBuilder)
    {
        if (optionsBuilder.IsConfigured)
            return;

        var connectionString =
            Environment.GetEnvironmentVariable("SHOP_CONNECTION_STRING")
            ?? "Server=(localdb)\\mssqllocaldb;Database=Shop;Trusted_Connection=True;TrustServerCertificate=True";

        optionsBuilder.UseSqlServer(connectionString);
    }
}

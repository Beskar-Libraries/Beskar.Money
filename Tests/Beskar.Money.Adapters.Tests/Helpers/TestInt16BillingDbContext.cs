using Beskar.Money.EntityFrameworkCore.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Beskar.Money.Adapters.Tests.Helpers;

public sealed class TestInt16BillingDbContext : DbContext
{
   public TestInt16BillingDbContext(DbContextOptions<TestInt16BillingDbContext> options)
      : base(options)
   {
   }

   public DbSet<TestInt16BillingEntity> Entries => Set<TestInt16BillingEntity>();

   protected override void OnModelCreating(ModelBuilder modelBuilder)
   {
      var entity = modelBuilder.Entity<TestInt16BillingEntity>();

      entity.ToTable("Int16BillingEntries");

      entity.HasKey(x => x.Id);

      entity.Property(x => x.ReportingCurrency)
         .HasIso4217NumericConversion();

      entity.Property(x => x.OptionalCurrency)
         .HasIso4217NumericConversion();

      entity.ComplexProperty(x => x.Amount)
         .HasMoneyColumns("AmountMinor", "AmountCurrency", storeCurrencyAsInt16: true);

      entity.ComplexProperty(x => x.LedgerTotal)
         .HasBigMoneyColumns("LedgerMinor", "LedgerCurrency", storeCurrencyAsInt16: true);

      entity.ComplexProperty(x => x.AppliedRate)
         .HasFxRateColumns("FxBase", "FxQuote", "FxRate", storeCurrencyAsInt16: true);
   }
}

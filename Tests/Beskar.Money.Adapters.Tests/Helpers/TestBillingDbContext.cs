using Beskar.Money.EntityFrameworkCore.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Beskar.Money.Adapters.Tests.Helpers;

public sealed class TestBillingDbContext : DbContext
{
   public TestBillingDbContext(DbContextOptions<TestBillingDbContext> options)
      : base(options)
   {
   }

   public DbSet<TestBillingEntity> Entries => Set<TestBillingEntity>();

   protected override void OnModelCreating(ModelBuilder modelBuilder)
   {
      var entity = modelBuilder.Entity<TestBillingEntity>();

      entity.ToTable("BillingEntries");

      entity.HasKey(x => x.Id);

      entity.Property(x => x.Reference)
         .HasMaxLength(64)
         .IsRequired();

      entity.Property(x => x.ReportingCurrency)
         .HasIso4217StringConversion();

      entity.Property(x => x.SettlementCurrency)
         .HasIso4217StringConversion();

      entity.ComplexProperty(x => x.Amount)
         .HasMoneyColumns("AmountMinor", "AmountCurrency");

      entity.ComplexProperty(x => x.Discount)
         .HasMoneyColumns("DiscountMinor", "DiscountCurrency");

      entity.ComplexProperty(x => x.LedgerTotal)
         .HasBigMoneyColumns("LedgerMinor", "LedgerCurrency");

      entity.ComplexProperty(x => x.OptionalLedgerAdjustment)
         .HasBigMoneyColumns("AdjustmentMinor", "AdjustmentCurrency");

      entity.ComplexProperty(x => x.AppliedRate)
         .HasFxRateColumns("FxBase", "FxQuote", "FxRate");

      entity.ComplexProperty(x => x.OptionalRate)
         .HasFxRateColumns("OptFxBase", "OptFxQuote", "OptFxRate");
   }
}

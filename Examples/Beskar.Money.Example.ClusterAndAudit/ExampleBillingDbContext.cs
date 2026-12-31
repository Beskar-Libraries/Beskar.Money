using Beskar.Money.EntityFrameworkCore.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Beskar.Money.Example.ClusterAndAudit;

/// <summary>
/// Sample SQLite EF Core context configured with <c>Beskar.Money.EntityFrameworkCore</c> converters and complex property mappings.
/// </summary>
public sealed class ExampleBillingDbContext : DbContext
{
   /// <summary>Initializes a new <see cref="ExampleBillingDbContext"/>.</summary>
   public ExampleBillingDbContext(DbContextOptions<ExampleBillingDbContext> options)
      : base(options)
   {
   }

   /// <summary>Gets the invoices table.</summary>
   public DbSet<InvoiceEntity> Invoices => Set<InvoiceEntity>();

   /// <inheritdoc />
   protected override void OnModelCreating(ModelBuilder modelBuilder)
   {
      var invoice = modelBuilder.Entity<InvoiceEntity>();

      invoice.ToTable("Invoices");

      invoice.HasKey(x => x.Id);

      invoice.Property(x => x.InvoiceNumber)
         .HasMaxLength(64)
         .IsRequired();

      invoice.Property(x => x.ReportingCurrency)
         .HasIso4217StringConversion();

      invoice.Property(x => x.SettlementCurrency)
         .HasIso4217StringConversion();

      invoice.ComplexProperty(x => x.Subtotal)
         .HasMoneyColumns("SubtotalMinor", "SubtotalCurrency");

      invoice.ComplexProperty(x => x.Discount)
         .HasMoneyColumns("DiscountMinor", "DiscountCurrency");

      invoice.ComplexProperty(x => x.Total)
         .HasMoneyColumns("TotalMinor", "TotalCurrency");

      invoice.ComplexProperty(x => x.LedgerRunningTotal)
         .HasBigMoneyColumns("LedgerTotalMinor", "LedgerTotalCurrency");

      invoice.ComplexProperty(x => x.AppliedFxRate)
         .HasFxRateColumns("FxBaseCurrency", "FxQuoteCurrency", "FxRate");
   }
}

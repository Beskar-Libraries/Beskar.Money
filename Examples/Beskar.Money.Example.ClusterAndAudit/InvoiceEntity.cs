using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Models;

namespace Beskar.Money.Example.ClusterAndAudit;

using Money = Beskar.Money.Contracts.Models.Money;

/// <summary>
/// Sample ledger invoice entity demonstrating EF Core persistence of required and nullable <see cref="Money"/>, <see cref="BigMoney"/>, <see cref="FxRate"/>, and <see cref="CurrencyCode"/>.
/// </summary>
public sealed class InvoiceEntity
{
   /// <summary>Gets or sets the primary key.</summary>
   public int Id { get; set; }

   /// <summary>Gets or sets the invoice reference number.</summary>
   public required string InvoiceNumber { get; set; }

   /// <summary>Gets or sets the invoice subtotal.</summary>
   public Money Subtotal { get; set; }

   /// <summary>Gets or sets an optional invoice discount.</summary>
   public Money? Discount { get; set; }

   /// <summary>Gets or sets the invoice grand total.</summary>
   public Money Total { get; set; }

   /// <summary>Gets or sets the cumulative 128-bit ledger running balance.</summary>
   public BigMoney LedgerRunningTotal { get; set; }

   /// <summary>Gets or sets the FX rate locked at checkout.</summary>
   public FxRate AppliedFxRate { get; set; }

   /// <summary>Gets or sets the primary reporting currency.</summary>
   public CurrencyCode ReportingCurrency { get; set; }

   /// <summary>Gets or sets an optional settlement override currency.</summary>
   public CurrencyCode? SettlementCurrency { get; set; }
}

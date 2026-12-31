using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Models;

namespace Beskar.Money.Adapters.Tests.Helpers;

using Money = Beskar.Money.Contracts.Models.Money;

public sealed class TestBillingEntity
{
   public int Id { get; set; }

   public required string Reference { get; set; }

   public Money Amount { get; set; }

   public Money? Discount { get; set; }

   public BigMoney LedgerTotal { get; set; }

   public BigMoney? OptionalLedgerAdjustment { get; set; }

   public FxRate AppliedRate { get; set; }

   public FxRate? OptionalRate { get; set; }

   public CurrencyCode ReportingCurrency { get; set; }

   public CurrencyCode? SettlementCurrency { get; set; }
}

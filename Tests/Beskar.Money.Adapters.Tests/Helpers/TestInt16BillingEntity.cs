using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Models;

namespace Beskar.Money.Adapters.Tests.Helpers;

using Money = Beskar.Money.Contracts.Models.Money;

public sealed class TestInt16BillingEntity
{
   public int Id { get; set; }

   public Money Amount { get; set; }

   public BigMoney LedgerTotal { get; set; }

   public FxRate AppliedRate { get; set; }

   public CurrencyCode ReportingCurrency { get; set; }

   public CurrencyCode? OptionalCurrency { get; set; }
}

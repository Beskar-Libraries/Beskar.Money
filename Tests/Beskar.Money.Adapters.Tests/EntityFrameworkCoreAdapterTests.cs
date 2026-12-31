using System.Globalization;
using Beskar.Money.Adapters.Tests.Helpers;
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Exceptions;
using Beskar.Money.Contracts.Models;
using Beskar.Money.EntityFrameworkCore.Converters;
using Beskar.Money.EntityFrameworkCore.Extensions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Beskar.Money.Adapters.Tests;

using Money = Beskar.Money.Contracts.Models.Money;

public sealed class EntityFrameworkCoreAdapterTests
{
   [Test]
   public async Task StringBackedEntityPersistsRequiredAndNullableMoneyBigMoneyFxRateAndCurrencyColumns()
   {
      await using var connection = new SqliteConnection("Data Source=:memory:");
      await connection.OpenAsync();

      var options = new DbContextOptionsBuilder<TestBillingDbContext>()
         .UseSqlite(connection)
         .Options;

      var huge = BigMoney.FromMinor(Int128.Parse("9876543210987654321098765", CultureInfo.InvariantCulture), CurrencyCode.EUR);
      var rate = new FxRate(CurrencyCode.EUR, CurrencyCode.USD, 1.0850m);

      await using (var writeDb = new TestBillingDbContext(options))
      {
         await writeDb.Database.EnsureCreatedAsync();

         writeDb.Entries.AddRange(
            new TestBillingEntity
            {
               Reference = "ORD-1",
               Amount = Money.FromMajor(149.97m, CurrencyCode.EUR),
               Discount = Money.FromMajor(-10.00m, CurrencyCode.EUR),
               LedgerTotal = huge,
               OptionalLedgerAdjustment = BigMoney.FromMinor(-500, CurrencyCode.EUR),
               AppliedRate = rate,
               ReportingCurrency = CurrencyCode.EUR,
               SettlementCurrency = CurrencyCode.USD
            },
            new TestBillingEntity
            {
               Reference = "ORD-2",
               Amount = Money.FromMajor(250.00m, CurrencyCode.JPY),
               Discount = null,
               LedgerTotal = huge,
               OptionalLedgerAdjustment = null,
               AppliedRate = rate,
               ReportingCurrency = CurrencyCode.JPY,
               SettlementCurrency = null
            });

         await writeDb.SaveChangesAsync();
      }

      await using var readDb = new TestBillingDbContext(options);
      var rows = await readDb.Entries.AsNoTracking().OrderBy(x => x.Reference).ToListAsync();

      await Assert.That(rows.Count).IsEqualTo(2);
      await Assert.That(rows[0].Amount).IsEqualTo(Money.FromMajor(149.97m, CurrencyCode.EUR));
      await Assert.That(rows[0].Discount).IsEqualTo(Money.FromMajor(-10.00m, CurrencyCode.EUR));
      await Assert.That(rows[0].LedgerTotal).IsEqualTo(huge);
      await Assert.That(rows[0].OptionalLedgerAdjustment).IsEqualTo(BigMoney.FromMinor(-500, CurrencyCode.EUR));
      await Assert.That(rows[0].AppliedRate).IsEqualTo(rate);
      await Assert.That(rows[0].ReportingCurrency).IsEqualTo(CurrencyCode.EUR);
      await Assert.That(rows[0].SettlementCurrency).IsEqualTo(CurrencyCode.USD);

      await Assert.That(rows[1].Amount).IsEqualTo(Money.FromMajor(250m, CurrencyCode.JPY));
      await Assert.That(rows[1].Discount).IsNull();
      await Assert.That(rows[1].OptionalLedgerAdjustment).IsNull();
      await Assert.That(rows[1].ReportingCurrency).IsEqualTo(CurrencyCode.JPY);
      await Assert.That(rows[1].SettlementCurrency).IsNull();
   }

   [Test]
   public async Task Int16NumericCurrencyEntityPersistsAllColumnsCompactly()
   {
      await using var connection = new SqliteConnection("Data Source=:memory:");
      await connection.OpenAsync();

      var options = new DbContextOptionsBuilder<TestInt16BillingDbContext>()
         .UseSqlite(connection)
         .Options;

      var rate = new FxRate(CurrencyCode.GBP, CurrencyCode.KWD, 0.395m);

      await using (var writeDb = new TestInt16BillingDbContext(options))
      {
         await writeDb.Database.EnsureCreatedAsync();

         writeDb.Entries.Add(new TestInt16BillingEntity
         {
            Amount = Money.FromMinor(12_345, CurrencyCode.KWD),
            LedgerTotal = BigMoney.FromMinor(Int128.Parse("-999999999999999999999999", CultureInfo.InvariantCulture), CurrencyCode.GBP),
            AppliedRate = rate,
            ReportingCurrency = CurrencyCode.GBP,
            OptionalCurrency = CurrencyCode.KWD
         });

         await writeDb.SaveChangesAsync();
      }

      await using var readDb = new TestInt16BillingDbContext(options);
      var loaded = await readDb.Entries.AsNoTracking().SingleAsync();

      await Assert.That(loaded.Amount).IsEqualTo(Money.FromMinor(12_345, CurrencyCode.KWD));
      await Assert.That(loaded.LedgerTotal.MinorUnits).IsEqualTo(Int128.Parse("-999999999999999999999999", CultureInfo.InvariantCulture));
      await Assert.That(loaded.AppliedRate).IsEqualTo(rate);
      await Assert.That(loaded.ReportingCurrency).IsEqualTo(CurrencyCode.GBP);
      await Assert.That(loaded.OptionalCurrency).IsEqualTo(CurrencyCode.KWD);
   }

   [Test]
   public async Task ValueConvertersFailClosedOnUndefinedAndCorruptedDatabaseValues()
   {
      var strConverter = new CurrencyCodeToStringConverter();
      var toStr = strConverter.ConvertToProviderExpression.Compile();
      var fromStr = strConverter.ConvertFromProviderExpression.Compile();

      await Assert.That(toStr(CurrencyCode.EUR)).IsEqualTo("EUR");
      await Assert.That(fromStr("EUR")).IsEqualTo(CurrencyCode.EUR);
      await Assert.That(fromStr(" eur ")).IsEqualTo(CurrencyCode.EUR);
      await Assert.That(() => toStr(CurrencyCode.None)).Throws<InvalidCurrencyException>();
      await Assert.That(() => fromStr("ZZZ")).Throws<FormatException>();
      await Assert.That(() => fromStr("")).Throws<FormatException>();

      var int16Converter = new CurrencyCodeToInt16Converter();
      var toInt16 = int16Converter.ConvertToProviderExpression.Compile();
      var fromInt16 = int16Converter.ConvertFromProviderExpression.Compile();

      await Assert.That(toInt16(CurrencyCode.EUR)).IsEqualTo((short)978);
      await Assert.That(fromInt16(978)).IsEqualTo(CurrencyCode.EUR);
      await Assert.That(() => toInt16(CurrencyCode.None)).Throws<InvalidCurrencyException>();
      await Assert.That(() => fromInt16(0)).Throws<InvalidCurrencyException>();
      await Assert.That(() => fromInt16(-5)).Throws<InvalidCurrencyException>();
      await Assert.That(() => fromInt16(9999)).Throws<InvalidCurrencyException>();

      var int128Converter = new Int128ToStringConverter();
      var toInt128Str = int128Converter.ConvertToProviderExpression.Compile();
      var fromInt128Str = int128Converter.ConvertFromProviderExpression.Compile();

      await Assert.That(fromInt128Str(toInt128Str(Int128.MinValue))).IsEqualTo(Int128.MinValue);
      await Assert.That(fromInt128Str(toInt128Str(Int128.MaxValue))).IsEqualTo(Int128.MaxValue);
      await Assert.That(() => fromInt128Str("not-a-number")).Throws<FormatException>();

      var modelBuilder = new ModelBuilder();
      var entity = modelBuilder.Entity<TestBillingEntity>();
      await Assert.That(() => entity.ComplexProperty(x => x.AppliedRate).HasFxRateColumns("a", "b", "c", ratePrecision: 0, rateScale: 0)).Throws<ArgumentOutOfRangeException>();
      await Assert.That(() => entity.ComplexProperty(x => x.AppliedRate).HasFxRateColumns("a", "b", "c", ratePrecision: 10, rateScale: 12)).Throws<ArgumentOutOfRangeException>();
   }
}

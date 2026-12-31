using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Exceptions;
using Beskar.Money.Contracts.Models;
using Beskar.Money.Serialization;
using Beskar.Money.Tests.Helpers;

namespace Beskar.Money.Tests;

using Money = Beskar.Money.Contracts.Models.Money;

public sealed class BigMoneyAndJsonTests
{
   [Test]
   public async Task BigMoneyMajorConversionsArithmeticAndOverflowGuardsWorkCleanly()
   {
      var hugeDecimal = decimal.MaxValue;
      var fromHuge = BigMoney.TryFromMajor(hugeDecimal, CurrencyCode.EUR);
      await Assert.That(fromHuge.HasValue).IsTrue();
      await Assert.That(fromHuge.Success.MinorUnits).IsEqualTo((Int128)decimal.MaxValue * 100);
      await Assert.That(fromHuge.Success.Metadata.Code).IsEqualTo(CurrencyCode.EUR);

      var backToDecimal = fromHuge.Success.TryToMajorDecimal();
      await Assert.That(backToDecimal.HasValue).IsTrue();
      await Assert.That(backToDecimal.Success).IsEqualTo(decimal.MaxValue);

      var tooBigForDecimal = BigMoney.FromMinor(Int128.MaxValue, CurrencyCode.EUR);
      await Assert.That(tooBigForDecimal.TryToMajorDecimal().Error.Code).IsEqualTo(MoneyErrorCode.Overflow);

      var exactFail = BigMoney.TryFromMajorExact(12.345m, CurrencyCode.EUR);
      await Assert.That(exactFail.Failed).IsTrue();
      await Assert.That(exactFail.Error.Code).IsEqualTo(MoneyErrorCode.PrecisionLoss);

      var exactOk = BigMoney.TryFromMajorExact(12.345m, CurrencyCode.KWD);
      await Assert.That(exactOk.HasValue).IsTrue();
      await Assert.That(exactOk.Success.MinorUnits).IsEqualTo((Int128)12_345);

      var rounded = BigMoney.FromMajor(10.005m, CurrencyCode.EUR, MoneyRoundingMode.AwayFromZero);
      await Assert.That(rounded.MinorUnits).IsEqualTo((Int128)1001);

      var widened = Money.FromMinor(500, CurrencyCode.EUR).ToBigMoney();
      BigMoney implicitWidened = Money.FromMinor(500, CurrencyCode.EUR);
      await Assert.That(widened).IsEqualTo(implicitWidened);
      await Assert.That(widened.FitsInMoney).IsTrue();
      await Assert.That(widened.ToMoney()).IsEqualTo(Money.FromMinor(500, CurrencyCode.EUR));

      var sum = BigMoney.TrySumExact([widened, rounded]);
      await Assert.That(sum.HasValue).IsTrue();
      await Assert.That(sum.Success.MinorUnits).IsEqualTo((Int128)1501);

      var sumOverflow = BigMoney.TrySumExact([BigMoney.FromMinor(Int128.MaxValue, CurrencyCode.EUR), BigMoney.FromMinor(1, CurrencyCode.EUR)]);
      await Assert.That(sumOverflow.Failed).IsTrue();
      await Assert.That(sumOverflow.Error.Code).IsEqualTo(MoneyErrorCode.Overflow);

      var minBig = BigMoney.FromMinor(Int128.MinValue, CurrencyCode.EUR);
      await Assert.That(minBig.TryNegate().Error.Code).IsEqualTo(MoneyErrorCode.Overflow);
      await Assert.That(minBig.TryAbs().Error.Code).IsEqualTo(MoneyErrorCode.Overflow);
      await Assert.That(() => minBig.ToMoney()).Throws<OverflowException>();
      await Assert.That(minBig.TryMultiplyBasisPoints(20_000).Error.Code).IsEqualTo(MoneyErrorCode.Overflow);
      await Assert.That(rounded.TryMultiplyBasisPoints(250).Success.MinorUnits).IsEqualTo((Int128)25);
   }

   [Test]
   public async Task BigMoneyFormattingAndParsingHandleInt128ExtremesAndFailClosedOnUninitialized()
   {
      var huge = BigMoney.FromMinor(Int128.Parse("-9876543210987654321098765", CultureInfo.InvariantCulture), CurrencyCode.EUR);
      await Assert.That(huge.ToString("G", CultureInfo.InvariantCulture)).IsEqualTo("-98765432109876543210987.65 EUR");
      await Assert.That(huge.ToString("I", CultureInfo.InvariantCulture)).IsEqualTo("EUR -98765432109876543210987.65");
      await Assert.That(huge.ToString("C", CultureInfo.InvariantCulture)).IsEqualTo("-€98765432109876543210987.65");
      await Assert.That(huge.ToString("N", CultureInfo.InvariantCulture)).IsEqualTo("-98765432109876543210987.65");
      await Assert.That(huge.ToString("M", CultureInfo.InvariantCulture)).IsEqualTo("-9876543210987654321098765 EUR");

      var utf8 = FormatBigUtf8(huge, "G");
      await Assert.That(utf8).IsEqualTo("-98765432109876543210987.65 EUR");
      await Assert.That(BigMoney.Parse(Encoding.UTF8.GetBytes(utf8), CultureInfo.InvariantCulture)).IsEqualTo(huge);
      await Assert.That(BigMoney.Parse("EUR\t-98765432109876543210987.65", CultureInfo.InvariantCulture)).IsEqualTo(huge);

      var minJpy = BigMoney.FromMinor(Int128.MinValue, CurrencyCode.JPY);
      var minJpyText = minJpy.ToString("G", CultureInfo.InvariantCulture);
      await Assert.That(BigMoney.Parse(minJpyText, CultureInfo.InvariantCulture)).IsEqualTo(minJpy);

      BigMoney uninit = default;
      await Assert.That(() => uninit.ToString()).Throws<InvalidCurrencyException>();
      await Assert.That(() => $"Big: {uninit}").Throws<InvalidCurrencyException>();
      await Assert.That(() => FormatBigUtf8(uninit, "G")).Throws<InvalidCurrencyException>();
      await Assert.That(BigMoney.TryParse("   "u8, CultureInfo.InvariantCulture, out _)).IsFalse();
   }

   [Test]
   public async Task NativeAotJsonConvertersHandleRoundTripsEscapesMultiSegmentAndRejectSmuggling()
   {
      var money = Money.FromMinor(14_997, CurrencyCode.EUR);
      var moneyJson = JsonSerializer.Serialize(money, MoneyJsonSerializerContext.Default.Money);
      await Assert.That(moneyJson).IsEqualTo("""{"minorUnits":14997,"currency":"EUR"}""");
      await Assert.That(JsonSerializer.Deserialize(moneyJson, MoneyJsonSerializerContext.Default.Money)).IsEqualTo(money);

      await Assert.That(JsonSerializer.Deserialize(""" "149.97 EUR" """, MoneyJsonSerializerContext.Default.Money)).IsEqualTo(money);
      await Assert.That(JsonSerializer.Deserialize(""" "149.97 \u0045UR" """, MoneyJsonSerializerContext.Default.Money)).IsEqualTo(money);
      await Assert.That(JsonSerializer.Deserialize("""{"minorUnits":14997,"currency":"\u0045UR","extra":{"nested":true}}""", MoneyJsonSerializerContext.Default.Money)).IsEqualTo(money);
      await Assert.That(JsonSerializer.Deserialize("""{"minorUnits":14997,"currency":978}""", MoneyJsonSerializerContext.Default.Money)).IsEqualTo(money);

      var escapedCurrency = JsonSerializer.Deserialize(""" "\u0045UR" """, MoneyJsonSerializerContext.Default.CurrencyCode);
      await Assert.That(escapedCurrency).IsEqualTo(CurrencyCode.EUR);
      var numericCurrency = JsonSerializer.Deserialize("978", MoneyJsonSerializerContext.Default.CurrencyCode);
      await Assert.That(numericCurrency).IsEqualTo(CurrencyCode.EUR);

      var big = BigMoney.FromMinor(Int128.Parse("123456789012345678901234567890", CultureInfo.InvariantCulture), CurrencyCode.USD);
      var bigJson = JsonSerializer.Serialize(big, MoneyJsonSerializerContext.Default.BigMoney);
      await Assert.That(bigJson).IsEqualTo("""{"minorUnits":"123456789012345678901234567890","currency":"USD"}""");
      await Assert.That(JsonSerializer.Deserialize(bigJson, MoneyJsonSerializerContext.Default.BigMoney)).IsEqualTo(big);
      await Assert.That(JsonSerializer.Deserialize("""{"minorUnits":42,"currency":840}""", MoneyJsonSerializerContext.Default.BigMoney)).IsEqualTo(BigMoney.FromMinor(42, CurrencyCode.USD));
      await Assert.That(JsonSerializer.Deserialize(""" "12.34 \u0055SD" """, MoneyJsonSerializerContext.Default.BigMoney)).IsEqualTo(BigMoney.FromMinor(1234, CurrencyCode.USD));

      var multiSegmentBytes = Encoding.UTF8.GetBytes("""{"minorUnits":14997,"currency":"EUR"}""");
      var sequence = ByteSegment.CreateSplit(multiSegmentBytes, 15);
      var fromSequence = ReadMoneyFromSequence(sequence);
      await Assert.That(fromSequence).IsEqualTo(money);

      await Assert.That(() => JsonSerializer.Deserialize("""{"minorUnits":100,"minorUnits":999,"currency":"EUR"}""", MoneyJsonSerializerContext.Default.Money)).Throws<JsonException>();
      await Assert.That(() => JsonSerializer.Deserialize("""{"minorUnits":100,"currency":"EUR","currency":"USD"}""", MoneyJsonSerializerContext.Default.Money)).Throws<JsonException>();
      await Assert.That(() => JsonSerializer.Deserialize("""{"minorUnits":"100","minorUnits":"999","currency":"EUR"}""", MoneyJsonSerializerContext.Default.BigMoney)).Throws<JsonException>();
      await Assert.That(() => JsonSerializer.Deserialize("""{"minorUnits":"100","currency":"EUR","currency":"USD"}""", MoneyJsonSerializerContext.Default.BigMoney)).Throws<JsonException>();
      await Assert.That(() => JsonSerializer.Serialize(default(Money), MoneyJsonSerializerContext.Default.Money)).Throws<JsonException>();
      await Assert.That(() => JsonSerializer.Serialize(default(BigMoney), MoneyJsonSerializerContext.Default.BigMoney)).Throws<JsonException>();
      await Assert.That(() => JsonSerializer.Serialize(CurrencyCode.None, MoneyJsonSerializerContext.Default.CurrencyCode)).Throws<JsonException>();
   }

   private static string FormatBigUtf8(BigMoney value, string format)
   {
      Span<byte> buf = stackalloc byte[96];
      var ok = value.TryFormat(buf, out var written, format.AsSpan(), CultureInfo.InvariantCulture);
      return ok ? Encoding.UTF8.GetString(buf[..written]) : string.Empty;
   }

   private static Money ReadMoneyFromSequence(ReadOnlySequence<byte> sequence)
   {
      var reader = new Utf8JsonReader(sequence);
      return JsonSerializer.Deserialize(ref reader, MoneyJsonSerializerContext.Default.Money);
   }
}

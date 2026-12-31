using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Exceptions;
using Beskar.Money.Contracts.Models;
using Beskar.Money.Validation;
using Beskar.Validation.Contracts.Models;

namespace Beskar.Money.Adapters.Tests;

using Money = Beskar.Money.Contracts.Models.Money;

public sealed class ValidationAdapterTests
{
   [Test]
   public async Task ValidateMoneyAndCurrencyEnforceBoundsAllowlistsAndAvoidDuplicateZeroErrors()
   {
      var errors = RunValidation(static (ref ctx) =>
      {
         ctx.ValidateCurrency("GoodCurrency", CurrencyCode.EUR);
         ctx.ValidateCurrency("BadCurrency", CurrencyCode.None);

         ctx.ValidateMoney("GoodMoney", Money.FromMajor(10m, CurrencyCode.EUR), expectedCurrency: CurrencyCode.EUR, requirePositive: true);
         ctx.ValidateMoney("DefaultMoney", default);
         ctx.ValidateMoney("WrongCurrency", Money.FromMajor(10m, CurrencyCode.USD), expectedCurrency: CurrencyCode.EUR);
         ctx.ValidateMoney("ZeroPositiveAndNonZero", Money.Zero(CurrencyCode.EUR), requirePositive: true, disallowZero: true);
         ctx.ValidateMoney("NegativeNonNeg", Money.FromMinor(-5, CurrencyCode.EUR), requireNonNegative: true);
         ctx.ValidateMoney("ZeroDisallowed", Money.Zero(CurrencyCode.EUR), disallowZero: true);

         ctx.ValidateMoneyRange("InRange", Money.FromMajor(50m, CurrencyCode.EUR), Money.FromMajor(10m, CurrencyCode.EUR), Money.FromMajor(100m, CurrencyCode.EUR));
         ctx.ValidateMoneyRange("OutOfRange", Money.FromMajor(200m, CurrencyCode.EUR), Money.FromMajor(10m, CurrencyCode.EUR), Money.FromMajor(100m, CurrencyCode.EUR));
         ctx.ValidateMoneyRange("RangeCurrencyMismatch", Money.FromMajor(50m, CurrencyCode.USD), Money.FromMajor(10m, CurrencyCode.EUR), Money.FromMajor(100m, CurrencyCode.EUR));
         ctx.ValidateMoneyRange("RangeInvalid", default, Money.FromMajor(10m, CurrencyCode.EUR), Money.FromMajor(100m, CurrencyCode.EUR));

         ctx.ValidateMoneyAllowedCurrencies("AllowedOk", Money.FromMajor(5m, CurrencyCode.EUR), [CurrencyCode.EUR, CurrencyCode.USD]);
         ctx.ValidateMoneyAllowedCurrencies("NotAllowed", Money.FromMajor(500m, CurrencyCode.JPY), [CurrencyCode.EUR, CurrencyCode.USD]);
         ctx.ValidateMoneyAllowedCurrencies("AllowedInvalid", default, [CurrencyCode.EUR]);
      });

      await Assert.That(errors.Length).IsEqualTo(11);
      await Assert.That(errors[0].Code).IsEqualTo(MoneyValidationErrorCodes.InvalidCurrency);
      await Assert.That(errors[1].Code).IsEqualTo(MoneyValidationErrorCodes.InvalidCurrency);
      await Assert.That(errors[2].Code).IsEqualTo(MoneyValidationErrorCodes.CurrencyMismatch);
      await Assert.That(errors[3].Code).IsEqualTo(MoneyValidationErrorCodes.MustBePositive);
      await Assert.That(errors[4].Code).IsEqualTo(MoneyValidationErrorCodes.MustBeNonNegative);
      await Assert.That(errors[5].Code).IsEqualTo(MoneyValidationErrorCodes.MustNotBeZero);
      await Assert.That(errors[6].Code).IsEqualTo(MoneyValidationErrorCodes.OutOfRange);
      await Assert.That(errors[7].Code).IsEqualTo(MoneyValidationErrorCodes.CurrencyMismatch);
      await Assert.That(errors[8].Code).IsEqualTo(MoneyValidationErrorCodes.InvalidCurrency);
      await Assert.That(errors[9].Code).IsEqualTo(MoneyValidationErrorCodes.CurrencyNotAllowed);
      await Assert.That(errors[10].Code).IsEqualTo(MoneyValidationErrorCodes.InvalidCurrency);
   }

   [Test]
   public async Task ValidateBigMoneyFxRateAllocationWeightsAndBasisPointsWorkCorrectly()
   {
      var errors = RunValidation(static (ref ctx) =>
      {
         ctx.ValidateBigMoney("BigOk", BigMoney.FromMinor(100, CurrencyCode.EUR), expectedCurrency: CurrencyCode.EUR, requirePositive: true);
         ctx.ValidateBigMoney("BigInvalid", default);
         ctx.ValidateBigMoney("BigMismatch", BigMoney.FromMinor(100, CurrencyCode.USD), expectedCurrency: CurrencyCode.EUR);
         ctx.ValidateBigMoney("BigZeroPos", BigMoney.Zero(CurrencyCode.EUR), requirePositive: true, disallowZero: true);
         ctx.ValidateBigMoney("BigNeg", BigMoney.FromMinor(-1, CurrencyCode.EUR), requireNonNegative: true);
         ctx.ValidateBigMoney("BigZero", BigMoney.Zero(CurrencyCode.EUR), disallowZero: true);

         ctx.ValidateFxRate("FxOk", new FxRate(CurrencyCode.EUR, CurrencyCode.USD, 1.08m));
         ctx.ValidateFxRate("FxBad", default);

         ctx.ValidateAllocationWeights("WeightsOk", [1L, 2L, 3L]);
         ctx.ValidateAllocationWeights("WeightsEmpty", []);
         ctx.ValidateAllocationWeights("WeightsNeg", [-1L, 2L]);
         ctx.ValidateAllocationWeights("WeightsZero", [0L, 0L]);

         ctx.ValidateBasisPoints("BpsOk", [8450, 1250, 300]);
         ctx.ValidateBasisPoints("BpsEmpty", []);
         ctx.ValidateBasisPoints("BpsNeg", [-100, 10_100]);
         ctx.ValidateBasisPoints("BpsWrongSum", [5000, 4000]);
      });

      await Assert.That(errors.Length).IsEqualTo(12);
      await Assert.That(errors[0].Code).IsEqualTo(MoneyValidationErrorCodes.InvalidCurrency);
      await Assert.That(errors[1].Code).IsEqualTo(MoneyValidationErrorCodes.CurrencyMismatch);
      await Assert.That(errors[2].Code).IsEqualTo(MoneyValidationErrorCodes.MustBePositive);
      await Assert.That(errors[3].Code).IsEqualTo(MoneyValidationErrorCodes.MustBeNonNegative);
      await Assert.That(errors[4].Code).IsEqualTo(MoneyValidationErrorCodes.MustNotBeZero);
      await Assert.That(errors[5].Code).IsEqualTo(MoneyValidationErrorCodes.InvalidFxRate);
      await Assert.That(errors[6].Code).IsEqualTo(MoneyValidationErrorCodes.InvalidAllocationWeights);
      await Assert.That(errors[7].Code).IsEqualTo(MoneyValidationErrorCodes.InvalidAllocationWeights);
      await Assert.That(errors[8].Code).IsEqualTo(MoneyValidationErrorCodes.InvalidAllocationWeights);
      await Assert.That(errors[9].Code).IsEqualTo(MoneyValidationErrorCodes.InvalidBasisPoints);
      await Assert.That(errors[10].Code).IsEqualTo(MoneyValidationErrorCodes.InvalidBasisPoints);
      await Assert.That(errors[11].Code).IsEqualTo(MoneyValidationErrorCodes.InvalidBasisPoints);
   }

   [Test]
   public async Task ValidationHelpersThrowOnInvalidConfigurationArguments()
   {
      await Assert.That(() => RunValidation(static (ref ctx) =>
         ctx.ValidateMoney("X", Money.FromMinor(10, CurrencyCode.EUR), expectedCurrency: (CurrencyCode)9999))).Throws<InvalidCurrencyException>();

      await Assert.That(() => RunValidation(static (ref ctx) =>
         ctx.ValidateBigMoney("X", BigMoney.FromMinor(10, CurrencyCode.EUR), expectedCurrency: (CurrencyCode)9999))).Throws<InvalidCurrencyException>();

      await Assert.That(() => RunValidation(static (ref ctx) =>
         ctx.ValidateMoneyRange("X", Money.FromMinor(10, CurrencyCode.EUR), default, Money.FromMinor(20, CurrencyCode.EUR)))).Throws<InvalidCurrencyException>();

      await Assert.That(() => RunValidation(static (ref ctx) =>
         ctx.ValidateMoneyRange("X", Money.FromMinor(10, CurrencyCode.EUR), Money.FromMinor(1, CurrencyCode.EUR), default))).Throws<InvalidCurrencyException>();

      await Assert.That(() => RunValidation(static (ref ctx) =>
         ctx.ValidateMoneyRange("X", Money.FromMinor(10, CurrencyCode.EUR), Money.FromMinor(1, CurrencyCode.EUR), Money.FromMinor(20, CurrencyCode.USD)))).Throws<CurrencyMismatchException>();

      await Assert.That(() => RunValidation(static (ref ctx) =>
         ctx.ValidateMoneyRange("X", Money.FromMinor(10, CurrencyCode.EUR), Money.FromMinor(50, CurrencyCode.EUR), Money.FromMinor(20, CurrencyCode.EUR)))).Throws<ArgumentException>();
   }

   private delegate void ValidationAction(ref ValidationContext context);

   private static ValidationError[] RunValidation(ValidationAction action)
   {
      var ctx = new ValidationContext(options: ValidationOptions.Default);
      action(ref ctx);
      using var result = ctx.Complete();
      return [.. result.Errors];
   }
}

using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Models;
using Beskar.Money.EntityFrameworkCore.Converters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Beskar.Money.EntityFrameworkCore.Extensions;

using Money = Beskar.Money.Contracts.Models.Money;

/// <summary>
/// Fluent EF Core model-building extensions for persisting <see cref="Money"/>, <see cref="BigMoney"/>, <see cref="FxRate"/>, and <see cref="CurrencyCode"/> columns.
/// </summary>
public static class MoneyPropertyBuilderExtensions
{
   extension(ComplexPropertyBuilder<Money> builder)
   {
      /// <summary>Maps a required or nullable <see cref="Money"/> complex property to explicit minor-unit and ISO 4217 currency columns.</summary>
      public ComplexPropertyBuilder<Money> HasMoneyColumns(
         string minorUnitsColumnName,
         string currencyColumnName,
         bool storeCurrencyAsInt16 = false)
      {
         ArgumentNullException.ThrowIfNull(builder);
         ArgumentException.ThrowIfNullOrWhiteSpace(minorUnitsColumnName);
         ArgumentException.ThrowIfNullOrWhiteSpace(currencyColumnName);

         if (string.Equals(minorUnitsColumnName, currencyColumnName, StringComparison.OrdinalIgnoreCase))
         {
            throw new ArgumentException("Minor units and currency column names must be distinct.", nameof(currencyColumnName));
         }

         var minorProp = builder.Property(x => x.MinorUnits)
            .HasColumnName(minorUnitsColumnName);

         var currencyProp = builder.Property(x => x.Currency)
            .HasColumnName(currencyColumnName);

         if (!builder.Metadata.IsNullable)
         {
            minorProp.IsRequired();
            currencyProp.IsRequired();
         }

         ConfigureCurrencyProperty(currencyProp, storeCurrencyAsInt16);
         return builder;
      }
   }

   extension(ComplexPropertyBuilder<BigMoney> builder)
   {
      /// <summary>Maps a required or nullable 128-bit <see cref="BigMoney"/> complex property to exact ASCII string-encoded minor units and ISO 4217 currency columns.</summary>
      public ComplexPropertyBuilder<BigMoney> HasBigMoneyColumns(
         string minorUnitsColumnName,
         string currencyColumnName,
         bool storeCurrencyAsInt16 = false)
      {
         ArgumentNullException.ThrowIfNull(builder);
         ArgumentException.ThrowIfNullOrWhiteSpace(minorUnitsColumnName);
         ArgumentException.ThrowIfNullOrWhiteSpace(currencyColumnName);

         if (string.Equals(minorUnitsColumnName, currencyColumnName, StringComparison.OrdinalIgnoreCase))
         {
            throw new ArgumentException("Minor units and currency column names must be distinct.", nameof(currencyColumnName));
         }

         var minorProp = builder.Property(x => x.MinorUnits)
            .HasColumnName(minorUnitsColumnName)
            .HasConversion<Int128ToStringConverter>()
            .HasMaxLength(44)
            .IsUnicode(false);

         var currencyProp = builder.Property(x => x.Currency)
            .HasColumnName(currencyColumnName);

         if (!builder.Metadata.IsNullable)
         {
            minorProp.IsRequired();
            currencyProp.IsRequired();
         }

         ConfigureCurrencyProperty(currencyProp, storeCurrencyAsInt16);
         return builder;
      }
   }

   extension(ComplexPropertyBuilder<FxRate> builder)
   {
      /// <summary>Maps a required or nullable <see cref="FxRate"/> complex property to explicit base currency, quote currency, and decimal rate columns.</summary>
      public ComplexPropertyBuilder<FxRate> HasFxRateColumns(
         string baseCurrencyColumnName,
         string quoteCurrencyColumnName,
         string rateColumnName,
         int ratePrecision = 28,
         int rateScale = 12,
         bool storeCurrencyAsInt16 = false)
      {
         ArgumentNullException.ThrowIfNull(builder);
         ArgumentException.ThrowIfNullOrWhiteSpace(baseCurrencyColumnName);
         ArgumentException.ThrowIfNullOrWhiteSpace(quoteCurrencyColumnName);
         ArgumentException.ThrowIfNullOrWhiteSpace(rateColumnName);

         if (string.Equals(baseCurrencyColumnName, quoteCurrencyColumnName, StringComparison.OrdinalIgnoreCase)
             || string.Equals(baseCurrencyColumnName, rateColumnName, StringComparison.OrdinalIgnoreCase)
             || string.Equals(quoteCurrencyColumnName, rateColumnName, StringComparison.OrdinalIgnoreCase))
         {
            throw new ArgumentException("FX rate column names must be distinct.", nameof(rateColumnName));
         }

         if (ratePrecision <= 0)
         {
            throw new ArgumentOutOfRangeException(nameof(ratePrecision), "Rate precision must be strictly positive.");
         }

         if (rateScale < 0 || rateScale > ratePrecision)
         {
            throw new ArgumentOutOfRangeException(nameof(rateScale), "Rate scale must be between 0 and ratePrecision.");
         }

         var baseProp = builder.Property(x => x.BaseCurrency)
            .HasColumnName(baseCurrencyColumnName);

         var quoteProp = builder.Property(x => x.QuoteCurrency)
            .HasColumnName(quoteCurrencyColumnName);

         ConfigureCurrencyProperty(baseProp, storeCurrencyAsInt16);
         ConfigureCurrencyProperty(quoteProp, storeCurrencyAsInt16);

         var rateProp = builder.Property(x => x.Rate)
            .HasColumnName(rateColumnName)
            .HasPrecision(ratePrecision, rateScale);

         if (!builder.Metadata.IsNullable)
         {
            baseProp.IsRequired();
            quoteProp.IsRequired();
            rateProp.IsRequired();
         }

         return builder;
      }
   }

   extension(PropertyBuilder<CurrencyCode> builder)
   {
      /// <summary>Configures a <see cref="CurrencyCode"/> column as a fixed 3-character ASCII ISO 4217 string.</summary>
      public PropertyBuilder<CurrencyCode> HasIso4217StringConversion()
      {
         ArgumentNullException.ThrowIfNull(builder);

         return builder
            .HasConversion<CurrencyCodeToStringConverter>()
            .HasMaxLength(3)
            .IsFixedLength()
            .IsUnicode(false);
      }

      /// <summary>Configures a <see cref="CurrencyCode"/> column as a compact ISO 4217 numeric <see cref="short"/>.</summary>
      public PropertyBuilder<CurrencyCode> HasIso4217NumericConversion()
      {
         ArgumentNullException.ThrowIfNull(builder);
         return builder.HasConversion<CurrencyCodeToInt16Converter>();
      }
   }

   extension(PropertyBuilder<CurrencyCode?> builder)
   {
      /// <summary>Configures a nullable <see cref="CurrencyCode"/> column as a fixed 3-character ASCII ISO 4217 string.</summary>
      public PropertyBuilder<CurrencyCode?> HasIso4217StringConversion()
      {
         ArgumentNullException.ThrowIfNull(builder);

         return builder
            .HasConversion<CurrencyCodeToStringConverter>()
            .HasMaxLength(3)
            .IsFixedLength()
            .IsUnicode(false);
      }

      /// <summary>Configures a nullable <see cref="CurrencyCode"/> column as a compact ISO 4217 numeric <see cref="short"/>.</summary>
      public PropertyBuilder<CurrencyCode?> HasIso4217NumericConversion()
      {
         ArgumentNullException.ThrowIfNull(builder);
         return builder.HasConversion<CurrencyCodeToInt16Converter>();
      }
   }

   private static void ConfigureCurrencyProperty(ComplexTypePropertyBuilder<CurrencyCode> propertyBuilder, bool storeCurrencyAsInt16)
   {
      if (storeCurrencyAsInt16)
      {
         propertyBuilder.HasConversion<CurrencyCodeToInt16Converter>();
      }
      else
      {
         propertyBuilder
            .HasConversion<CurrencyCodeToStringConverter>()
            .HasMaxLength(3)
            .IsFixedLength()
            .IsUnicode(false);
      }
   }
}

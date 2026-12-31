using Beskar.Memory.Code.EnumGenerator.Attributes;

namespace Beskar.Money.Contracts.Enums;

/// <summary>
/// Rounding modes for converting fractional decimal values or FX rates into exact integer minor units.
/// </summary>
[FastEnum]
public enum MoneyRoundingMode : byte
{
   /// <summary>Round half to nearest even integer (banker's rounding).</summary>
   ToEven = 0,

   /// <summary>Round half away from zero (commercial rounding).</summary>
   AwayFromZero = 1,

   /// <summary>Truncate fractional digits toward zero.</summary>
   TowardZero = 2,

   /// <summary>Round toward positive infinity (ceiling).</summary>
   ToPositiveInfinity = 3,

   /// <summary>Round toward negative infinity (floor).</summary>
   ToNegativeInfinity = 4
}

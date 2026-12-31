using Beskar.Memory.Code.EnumGenerator.Attributes;

namespace Beskar.Money.Contracts.Enums;

/// <summary>
/// Categorized error codes returned by monetary arithmetic, allocation, and FX conversion operations.
/// </summary>
[FastEnum]
public enum MoneyErrorCode : byte
{
   /// <summary>No error occurred.</summary>
   None = 0,

   /// <summary>The supplied currency code is unspecified or not defined in the ISO 4217 registry.</summary>
   InvalidCurrency = 1,

   /// <summary>An operation combined two monetary values with different currencies.</summary>
   CurrencyMismatch = 2,

   /// <summary>An arithmetic calculation exceeded integer bounds.</summary>
   Overflow = 3,

   /// <summary>A divisor or weight sum was zero.</summary>
   DivisionByZero = 4,

   /// <summary>An exact conversion rejected fractional sub-minor digits that would lose precision.</summary>
   PrecisionLoss = 5,

   /// <summary>The text or UTF-8 payload could not be parsed as a valid monetary value.</summary>
   InvalidFormat = 6,

   /// <summary>Allocation weights were empty, negative, or summed to zero or overflowed.</summary>
   InvalidWeights = 7,

   /// <summary>The provided destination span was smaller than the required allocation count.</summary>
   DestinationTooSmall = 8,

   /// <summary>No direct, inverse, or triangulated FX rate existed for the requested currency pair.</summary>
   FxRateNotFound = 9,

   /// <summary>The FX rate snapshot has expired relative to the active clock.</summary>
   FxSnapshotExpired = 10,

   /// <summary>The FX rate snapshot metadata or rate table was invalid.</summary>
   FxSnapshotInvalid = 11,

   /// <summary>An incoming FX rate snapshot version was not strictly newer than the active version.</summary>
   FxVersionRegression = 12,

   /// <summary>A general argument failed validation.</summary>
   InvalidArgument = 13,

   /// <summary>A replicated FX payload failed cryptographic signature verification.</summary>
   SignatureInvalid = 14,

   /// <summary>A replicated FX payload failed replay or freshness verification.</summary>
   ReplayDetected = 15
}

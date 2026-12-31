namespace Beskar.Money.DependencyInjection;

/// <summary>
/// Configuration options for registering <c>Beskar.Money</c> services.
/// </summary>
public sealed class BeskarMoneyOptions
{
   /// <summary>Gets or sets the maximum number of historical FX rate snapshots retained in memory (default <c>128</c>).</summary>
   public int MaxRetainedFxSnapshots { get; set; } = 128;
}

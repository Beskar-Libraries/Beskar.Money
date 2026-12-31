using Beskar.Money.Contracts.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace Beskar.Money.DependencyInjection;

/// <summary>
/// Fluent builder for configuring <c>Beskar.Money</c> core services and optional Beskar ecosystem adapters.
/// </summary>
public sealed class BeskarMoneyBuilder
{
   /// <summary>Gets the underlying service collection.</summary>
   public IServiceCollection Services { get; }

   /// <summary>Initializes a new <see cref="BeskarMoneyBuilder"/>.</summary>
   public BeskarMoneyBuilder(IServiceCollection services)
   {
      ArgumentNullException.ThrowIfNull(services);
      Services = services;
   }

   /// <summary>Registers a singleton <see cref="IMoneyObserver"/> instance.</summary>
   public BeskarMoneyBuilder AddObserver(IMoneyObserver observer)
   {
      ArgumentNullException.ThrowIfNull(observer);
      Services.AddSingleton(observer);
      return this;
   }

   /// <summary>Registers a singleton <see cref="IMoneyObserver"/> constructed via factory.</summary>
   public BeskarMoneyBuilder AddObserver(Func<IServiceProvider, IMoneyObserver> factory)
   {
      ArgumentNullException.ThrowIfNull(factory);
      Services.AddSingleton(factory);
      return this;
   }
}

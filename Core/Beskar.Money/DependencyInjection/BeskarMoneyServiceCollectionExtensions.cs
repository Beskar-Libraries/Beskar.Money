using Beskar.Money.Contracts.Interfaces;
using Beskar.Money.Fx;
using Beskar.Money.Observers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Beskar.Money.DependencyInjection;

/// <summary>
/// Dependency-injection registration extensions for <c>Beskar.Money</c>.
/// </summary>
public static class BeskarMoneyServiceCollectionExtensions
{
   extension(IServiceCollection services)
   {
      /// <summary>Registers core <c>Beskar.Money</c> FX snapshot store and converter services.</summary>
      public BeskarMoneyBuilder AddBeskarMoney(Action<BeskarMoneyOptions>? configure = null)
      {
         ArgumentNullException.ThrowIfNull(services);

         var options = new BeskarMoneyOptions();
         configure?.Invoke(options);

         if (options.MaxRetainedFxSnapshots < 1)
         {
            throw new ArgumentOutOfRangeException(nameof(configure), "MaxRetainedFxSnapshots must be at least 1.");
         }

         services.TryAddSingleton(TimeProvider.System);
         services.TryAddSingleton<MoneyObserverDispatcher>(sp =>
            new MoneyObserverDispatcher(sp.GetServices<IMoneyObserver>()));

         services.TryAddSingleton<InMemoryFxRateStore>(sp => new InMemoryFxRateStore(
            options.MaxRetainedFxSnapshots,
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<MoneyObserverDispatcher>()));

         services.TryAddSingleton<IMutableFxRateStore>(sp => sp.GetRequiredService<InMemoryFxRateStore>());
         services.TryAddSingleton<IFxRateStore>(sp => sp.GetRequiredService<IMutableFxRateStore>());
         services.TryAddSingleton<IFxConverter>(sp => new FxConverter(
            sp.GetRequiredService<IFxRateStore>(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<MoneyObserverDispatcher>()));

         return new BeskarMoneyBuilder(services);
      }
   }
}

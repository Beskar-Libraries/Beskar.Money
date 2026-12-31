using Beskar.Money.Contracts.Interfaces;
using Beskar.Money.DependencyInjection;
using Beskar.Money.Mqtt.Options;
using Beskar.Money.Mqtt.Sync;
using Beskar.Money.Observers;
using Beskar.Mqtt.Common.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Beskar.Money.Mqtt.DependencyInjection;

/// <summary>
/// Fluent builder extensions registering <see cref="MqttFxRateClusterSync"/> with reusable per-provider cloned HMAC key material.
/// </summary>
public static class BeskarMoneyMqttExtensions
{
   extension(BeskarMoneyBuilder builder)
   {
      /// <summary>Registers <see cref="MqttFxRateClusterSync"/> replicating FX rate snapshots across cluster nodes over MQTT v5.0.</summary>
      public BeskarMoneyBuilder UseMqttFxSync(Action<MqttFxRateSyncOptions>? configure = null)
      {
         ArgumentNullException.ThrowIfNull(builder);

         var template = new MqttFxRateSyncOptions();
         configure?.Invoke(template);

         var storedTemplate = template.Clone();
         storedTemplate.Validate();

         builder.Services.Replace(ServiceDescriptor.Singleton(sp =>
            new MqttFxRateClusterSync(
               sp.GetRequiredService<IMqttClient>(),
               sp.GetRequiredService<IMutableFxRateStore>(),
               storedTemplate.Clone(),
               sp.GetRequiredService<TimeProvider>(),
               sp.GetRequiredService<MoneyObserverDispatcher>(),
               sp.GetService<ILogger<MqttFxRateClusterSync>>())));

         return builder;
      }
   }
}

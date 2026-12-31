using Beskar.Audit.Contracts.Interfaces;
using Beskar.Money.Contracts.Interfaces;
using Beskar.Money.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Beskar.Money.Audit;

/// <summary>
/// Fluent builder extensions attaching <see cref="BeskarAuditMoneyObserver"/> to <c>Beskar.Money</c>.
/// </summary>
public static class BeskarMoneyAuditExtensions
{
   private static readonly Func<IServiceProvider, IMoneyObserver> ForwardObserverFactory =
      static sp => sp.GetRequiredService<BeskarAuditMoneyObserver>();

   extension(BeskarMoneyBuilder builder)
   {
      /// <summary>Registers <see cref="BeskarAuditMoneyObserver"/> forwarding monetary events to <see cref="IAuditRecorder"/>.</summary>
      public BeskarMoneyBuilder UseBeskarAudit(bool recordConversions = false)
      {
         ArgumentNullException.ThrowIfNull(builder);

         var hasForwardingObserver = false;

         for (var i = 0; i < builder.Services.Count; i++)
         {
            var descriptor = builder.Services[i];

            if (descriptor.ServiceType == typeof(IMoneyObserver)
                && ReferenceEquals(descriptor.ImplementationFactory, ForwardObserverFactory))
            {
               hasForwardingObserver = true;
               break;
            }
         }

         builder.Services.Replace(ServiceDescriptor.Singleton(sp => new BeskarAuditMoneyObserver(
            sp.GetRequiredService<IAuditRecorder>(),
            recordConversions)));

         if (!hasForwardingObserver)
         {
            builder.Services.AddSingleton(ForwardObserverFactory);
         }

         return builder;
      }
   }
}

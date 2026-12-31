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
   extension(BeskarMoneyBuilder builder)
   {
      /// <summary>Registers <see cref="BeskarAuditMoneyObserver"/> forwarding monetary events to <see cref="IAuditRecorder"/>.</summary>
      public BeskarMoneyBuilder UseBeskarAudit(bool recordConversions = false)
      {
         ArgumentNullException.ThrowIfNull(builder);

         var alreadyRegistered = false;

         for (var i = 0; i < builder.Services.Count; i++)
         {
            if (builder.Services[i].ServiceType == typeof(BeskarAuditMoneyObserver))
            {
               alreadyRegistered = true;
               break;
            }
         }

         builder.Services.Replace(ServiceDescriptor.Singleton(sp => new BeskarAuditMoneyObserver(
            sp.GetRequiredService<IAuditRecorder>(),
            recordConversions)));

         if (!alreadyRegistered)
         {
            builder.Services.AddSingleton<IMoneyObserver>(sp => sp.GetRequiredService<BeskarAuditMoneyObserver>());
         }

         return builder;
      }
   }
}

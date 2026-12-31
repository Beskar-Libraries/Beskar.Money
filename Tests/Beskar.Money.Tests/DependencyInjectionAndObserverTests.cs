using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Interfaces;
using Beskar.Money.Contracts.Models;
using Beskar.Money.DependencyInjection;
using Beskar.Money.Fx;
using Beskar.Money.Observers;
using Beskar.Money.Tests.Helpers;
using Microsoft.Extensions.DependencyInjection;

namespace Beskar.Money.Tests;

using Money = Beskar.Money.Contracts.Models.Money;

public sealed class DependencyInjectionAndObserverTests
{
   [Test]
   public async Task ServiceCollectionRegistrationWiresStoreConverterAndShieldedObservers()
   {
      var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero));
      var recordingObserver = new SignalingMoneyObserver();

      var services = new ServiceCollection();
      services.AddSingleton<TimeProvider>(clock);
      services.AddBeskarMoney(o => o.MaxRetainedFxSnapshots = 8)
         .AddObserver(new ThrowingMoneyObserver())
         .AddObserver(_ => recordingObserver);

      await using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

      var mutableStore = provider.GetRequiredService<IMutableFxRateStore>();
      var readStore = provider.GetRequiredService<IFxRateStore>();
      var converter = provider.GetRequiredService<IFxConverter>();

      await Assert.That(ReferenceEquals(mutableStore, readStore)).IsTrue();

      var snap = FxRateSnapshot.CreateBuilder("di-v1", 1, "ECB", clock.GetUtcNow(), clock.GetUtcNow().AddHours(1), CurrencyCode.EUR)
         .AddRate(CurrencyCode.EUR, CurrencyCode.USD, 1.10m)
         .Build();

      var published = await mutableStore.PublishAsync(snap, actorId: "di-test");
      await Assert.That(published.HasValue).IsTrue();

      var converted = await converter.ConvertAsync(Money.FromMajor(10m, CurrencyCode.EUR), CurrencyCode.USD);
      await Assert.That(converted.HasValue).IsTrue();
      await Assert.That(converted.Success.Converted).IsEqualTo(Money.FromMajor(11m, CurrencyCode.USD));

      var events = recordingObserver.Snapshot;
      await Assert.That(events.Length).IsEqualTo(2);
      await Assert.That(events[0].Operation).IsEqualTo(MoneyOperationKind.FxSnapshotPublished);
      await Assert.That(events[1].Operation).IsEqualTo(MoneyOperationKind.FxConversion);
      await Assert.That(events[1].TimestampUtc).IsEqualTo(clock.GetUtcNow());
   }

   [Test]
   public async Task InvalidOptionsAndNullObserversAreHandledSafely()
   {
      var services = new ServiceCollection();
      await Assert.That(() => services.AddBeskarMoney(o => o.MaxRetainedFxSnapshots = 0)).Throws<ArgumentOutOfRangeException>();

      var rawObservers = new IMoneyObserver[2];
      rawObservers[1] = new ThrowingMoneyObserver();
      var dispatcher = new MoneyObserverDispatcher(rawObservers);
      await Assert.That(dispatcher.HasObservers).IsTrue();

      await dispatcher.DispatchAsync(new MoneyEvent(
         DateTimeOffset.UtcNow,
         MoneyOperationKind.Allocation,
         Succeeded: true));

      var emptyDispatcher = new MoneyObserverDispatcher();
      await Assert.That(emptyDispatcher.HasObservers).IsFalse();
      await emptyDispatcher.DispatchAsync(new MoneyEvent(
         DateTimeOffset.UtcNow,
         MoneyOperationKind.Allocation,
         Succeeded: true));
   }
}

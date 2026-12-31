using Beskar.Mqtt.Client;
using Beskar.Mqtt.Common.Builders.Connecting;
using Beskar.Mqtt.Common.Interfaces;
using Beskar.Mqtt.Protocol.Enums;
using Beskar.Mqtt.Server;
using Beskar.Networking.Transports.Memory;
using Beskar.Networking.Transports.Memory.Extensions;

namespace Beskar.Money.Adapters.Tests.Helpers;

public sealed class MqttMoneyTestHarness : IAsyncDisposable
{
   private readonly List<IMqttClient> _clients = [];
   private readonly MemoryEndPoint _endPoint;

   public MqttServer Server { get; }

   private MqttMoneyTestHarness(MqttServer server, MemoryEndPoint endPoint)
   {
      Server = server;
      _endPoint = endPoint;
   }

   public static async Task<MqttMoneyTestHarness> StartMemoryAsync()
   {
      var endPoint = new MemoryEndPoint($"beskar-money-test-{Guid.NewGuid():N}");
      var server = MqttServerFactory.CreateBuilder()
         .UseMemory(endPoint)
         .WithDefaultClientIdGenerator()
         .Build();

      var started = await server.StartAsync();

      if (started.Failed)
      {
         throw new InvalidOperationException($"Failed to start memory MQTT server: {started.Error.Detail}");
      }

      return new MqttMoneyTestHarness(server, endPoint);
   }

   public async Task<IMqttClient> ConnectClientAsync(string clientId)
   {
      var client = MqttClientFactory.Create(new MemoryNetworkClient(new MemoryTransportOptions()));

      var options = new ConnectOptionsBuilder(_endPoint)
         .WithClientId(clientId)
         .WithProtocolVersion(MqttProtocolVersion.V50)
         .WithCleanSession(true)
         .WithTimeout(TimeSpan.FromSeconds(5))
         .Build();

      var result = await client.ConnectAsync(options);

      if (result.Failed)
      {
         await client.DisposeAsync();
         throw new InvalidOperationException($"Failed to connect MQTT test client '{clientId}': {result.Error.Detail}");
      }

      _clients.Add(client);
      return client;
   }

   public async ValueTask DisposeAsync()
   {
      for (var i = 0; i < _clients.Count; i++)
      {
         await _clients[i].DisposeAsync();
      }

      await Server.DisposeAsync();
   }
}

using System;
using System.Globalization;
using Unity.Entities;
using Unity.NetCode;
using Unity.Networking.Transport;
using UnityEngine;

namespace RECON.Entities
{
    /// <summary>
    /// Reads the allocated internal UDP port, creates the server world without auto-listening,
    /// enables Netcode connection approval, then opens the socket.
    /// </summary>
    [UnityEngine.Scripting.Preserve]
    public sealed class RECONDedicatedServerBootstrap : ClientServerBootstrap
    {
        private const ushort LocalDevelopmentPort = 7979;
        private const string PortEnvironmentVariable = "RECON_UDP_PORT";
        private const string PortArgument = "-reconPort";

        public override bool Initialize(string defaultWorldName)
        {
            Application.runInBackground = true;
            if (RequestedPlayType != PlayType.Server)
                return base.Initialize(defaultWorldName);

            ushort port = ReadListenPort();
            var listenEndpoint = NetworkEndpoint.AnyIpv4.WithPort(port);
            DefaultListenAddress = listenEndpoint;

            // Prevent ClientServerBootstrap from listening before approval is enabled.
            AutoConnectPort = 0;
            bool initialized = base.Initialize(defaultWorldName);
            if (!initialized)
                throw new InvalidOperationException("RECON dedicated server bootstrap did not create the default worlds.");

            bool serverWorldFound = false;
            foreach (var world in World.All)
            {
                if (world == null || !world.IsServer())
                    continue;

                using var driverQuery = world.EntityManager.CreateEntityQuery(
                    ComponentType.ReadWrite<NetworkStreamDriver>());
                if (driverQuery.IsEmptyIgnoreFilter)
                    throw new InvalidOperationException("Netcode NetworkStreamDriver singleton was not created in the server world.");

                var driver = driverQuery.GetSingletonRW<NetworkStreamDriver>();
                driver.ValueRW.RequireConnectionApproval = true;
                driver.ValueRW.Listen(listenEndpoint);
                serverWorldFound = true;
            }

            if (!serverWorldFound)
                throw new InvalidOperationException("No Netcode server world was created; refusing to report a ready server.");

            Debug.Log($"RECON dedicated server listening on 0.0.0.0:{port}/UDP with connection approval required.");
            return true;
        }

        private static ushort ReadListenPort()
        {
            string value = Environment.GetEnvironmentVariable(PortEnvironmentVariable);
            string source = PortEnvironmentVariable;
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (!string.Equals(args[i], PortArgument, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (i + 1 >= args.Length)
                    throw new InvalidOperationException($"{PortArgument} requires a UDP port value.");
                value = args[i + 1];
                source = PortArgument;
                break;
            }

            if (string.IsNullOrWhiteSpace(value))
            {
#if UNITY_SERVER
                throw new InvalidOperationException($"Missing {PortEnvironmentVariable}. Refusing to start a dedicated server without an allocated UDP port.");
#else
                Debug.LogWarning($"No {PortEnvironmentVariable} supplied; using local development port {LocalDevelopmentPort}.");
                return LocalDevelopmentPort;
#endif
            }

            if (!ushort.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out ushort port) || port == 0)
                throw new InvalidOperationException($"Invalid UDP port '{value}' from {source}. Expected an integer from 1 to 65535.");
            return port;
        }
    }
}

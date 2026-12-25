using System;
using System.Globalization;
using Unity.NetCode;
using Unity.Networking.Transport;
using UnityEngine;

namespace RECON.Entities
{
    /// <summary>
    /// Reads the dedicated server's internal UDP listen port before Netcode creates its worlds.
    /// Hosting platforms should inject RECON_UDP_PORT or pass -reconPort <port>.
    /// The server binds AnyIpv4 so it listens on the container's network interfaces.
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
            if (RequestedPlayType == PlayType.Server)
            {
                ushort port = ReadListenPort();
                AutoConnectPort = port;
                DefaultListenAddress = NetworkEndpoint.AnyIpv4.WithPort(port);
                Debug.Log($"RECON dedicated server listening on 0.0.0.0:{port} (UDP).");
            }
            return base.Initialize(defaultWorldName);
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

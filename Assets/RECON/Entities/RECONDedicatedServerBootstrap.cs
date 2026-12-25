using System;
using System.Globalization;
using Unity.NetCode;
using Unity.Networking.Transport;
using UnityEngine;

namespace RECON.Entities
{
    /// <summary>
    /// Creates the server world but deliberately does not open the UDP socket.
    /// RECONServerAdmissionBootstrapSystem opens it only after Matchmaker roster validation.
    /// </summary>
    [UnityEngine.Scripting.Preserve]
    public sealed class RECONDedicatedServerBootstrap : ClientServerBootstrap
    {
        private const ushort LocalDevelopmentPort = 7979;
        public const string PortEnvironmentVariable = "RECON_UDP_PORT";
        public const string PortArgument = "-reconPort";

        public override bool Initialize(string defaultWorldName)
        {
            Application.runInBackground = true;
            if (RequestedPlayType != PlayType.Server)
                return base.Initialize(defaultWorldName);

            // Disable Netcode's automatic listen path. The trusted roster loader opens the
            // socket only after the Matchmaker response and signing configuration are verified.
            AutoConnectPort = 0;
            DefaultListenAddress = NetworkEndpoint.AnyIpv4.WithPort(ReadListenPort());
            return base.Initialize(defaultWorldName);
        }

        public static ushort ReadListenPort()
        {
            string value = Environment.GetEnvironmentVariable(PortEnvironmentVariable);
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (!string.Equals(args[i], PortArgument, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (i + 1 >= args.Length)
                    throw new InvalidOperationException($"{PortArgument} requires a UDP port value.");
                value = args[i + 1];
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
                throw new InvalidOperationException($"Invalid UDP port '{value}'. Expected an integer from 1 to 65535.");
            return port;
        }
    }
}

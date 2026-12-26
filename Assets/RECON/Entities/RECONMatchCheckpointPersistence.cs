using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Unity.Collections;
using Unity.Entities;
using Unity.NetCode;
using UnityEngine;

namespace RECON.Entities
{
    [Serializable]
    public sealed class RECONMatchCheckpointEnvelope
    {
        public string Payload;
        public string Signature;
    }

    [Serializable]
    public sealed class RECONMatchCheckpointData
    {
        public int SchemaVersion = 1;
        public string MatchId;
        public string EnvironmentId;
        public long SavedAtUnixSeconds;
        public int Sequence;
        public RECONMatchRuntime Runtime;
        public RECONMatchCheckpointPlayer[] Players;
    }

    [Serializable]
    public sealed class RECONMatchCheckpointPlayer
    {
        public string UnityPlayerId;
        public int SquadId;
        public bool WasAdmitted;
        public bool HasEverSpawned;
        public bool HasRecoverySnapshot;
        public bool WasEliminated;
        public RECONPlayerRecoverySnapshot Snapshot;
    }

    /// <summary>
    /// Versioned, HMAC-authenticated checkpoint storage. The default path is local persistent
    /// storage; production hosting must mount a durable volume or replace this adapter with a
    /// backend-backed implementation. Never accept checkpoint data from a game client.
    /// </summary>
    public static class RECONMatchCheckpointStore
    {
        public const int CurrentSchemaVersion = 1;
        public const int MaximumCheckpointAgeSeconds = 45;

        public static void Save(RECONMatchCheckpointData data, string secret)
        {
            if (data == null || string.IsNullOrWhiteSpace(data.MatchId) ||
                string.IsNullOrWhiteSpace(data.EnvironmentId))
                throw new ArgumentException("Checkpoint identity is incomplete.");
            if (Encoding.UTF8.GetByteCount(secret ?? string.Empty) < 32)
                throw new InvalidOperationException("Checkpoint HMAC secret must contain at least 32 UTF-8 bytes.");

            string json = CreateSignedEnvelopeJson(data, secret);
            string path = GetPath(data.MatchId);
            string directory = Path.GetDirectoryName(path);
            Directory.CreateDirectory(directory);
            string temporary = path + ".tmp";
            File.WriteAllText(temporary, json, new UTF8Encoding(false));
            if (File.Exists(path))
            {
                try
                {
                    File.Replace(temporary, path, null);
                }
                catch (PlatformNotSupportedException)
                {
                    File.Delete(path);
                    File.Move(temporary, path);
                }
                catch (NotSupportedException)
                {
                    File.Delete(path);
                    File.Move(temporary, path);
                }
            }
            else
            {
                File.Move(temporary, path);
            }
        }

        public static string CreateSignedEnvelopeJson(RECONMatchCheckpointData data, string secret)
        {
            if (data == null || string.IsNullOrWhiteSpace(data.MatchId) ||
                string.IsNullOrWhiteSpace(data.EnvironmentId))
                throw new ArgumentException("Checkpoint identity is incomplete.");
            if (Encoding.UTF8.GetByteCount(secret ?? string.Empty) < 32)
                throw new InvalidOperationException("Checkpoint HMAC secret must contain at least 32 UTF-8 bytes.");
            data.SchemaVersion = CurrentSchemaVersion;
            data.SavedAtUnixSeconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            string payload = JsonUtility.ToJson(data);
            return JsonUtility.ToJson(new RECONMatchCheckpointEnvelope
            {
                Payload = payload,
                Signature = Sign(payload, secret)
            });
        }

        public static void Delete(string matchId)
        {
            if (string.IsNullOrWhiteSpace(matchId)) return;
            string path = GetPath(matchId);
            if (File.Exists(path)) File.Delete(path);
            string temporary = path + ".tmp";
            if (File.Exists(temporary)) File.Delete(temporary);
        }

        public static bool TryLoad(string matchId, string environmentId, string secret,
            out RECONMatchCheckpointData data, out string error)
        {
            data = null;
            error = null;
            string path = GetPath(matchId);
            if (!File.Exists(path)) return false;

            try
            {
                if (Encoding.UTF8.GetByteCount(secret ?? string.Empty) < 32)
                    throw new InvalidOperationException("Checkpoint HMAC secret is missing or too short.");
                var envelope = JsonUtility.FromJson<RECONMatchCheckpointEnvelope>(File.ReadAllText(path));
                if (envelope == null || string.IsNullOrEmpty(envelope.Payload) ||
                    string.IsNullOrEmpty(envelope.Signature))
                    throw new InvalidDataException("Checkpoint envelope is incomplete.");
                string expected = Sign(envelope.Payload, secret);
                if (!FixedTimeEquals(expected, envelope.Signature))
                    throw new InvalidDataException("Checkpoint signature validation failed.");

                var parsed = JsonUtility.FromJson<RECONMatchCheckpointData>(envelope.Payload);
                if (parsed == null || parsed.SchemaVersion != CurrentSchemaVersion)
                    throw new InvalidDataException("Checkpoint schema version is unsupported.");
                if (!string.Equals(parsed.MatchId, matchId, StringComparison.Ordinal) ||
                    !string.Equals(parsed.EnvironmentId, environmentId, StringComparison.Ordinal))
                    throw new InvalidDataException("Checkpoint match or environment identity does not match this allocation.");
                long age = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - parsed.SavedAtUnixSeconds;
                if (age < 0 || age > MaximumCheckpointAgeSeconds)
                    throw new InvalidDataException("Checkpoint is outside the permitted recovery age.");
                if (parsed.Runtime.State != 1 && parsed.Runtime.State != 2)
                    throw new InvalidDataException("Only warmup or active matches can be recovered.");
                if (parsed.Players == null || parsed.Players.Length == 0 || parsed.Players.Length > 100)
                    throw new InvalidDataException("Checkpoint player roster is invalid.");

                data = parsed;
                return true;
            }
            catch (Exception exception)
            {
                error = exception.Message;
                return false;
            }
        }

        public static bool TryLoadEnvelopeJson(string envelopeJson, string matchId,
            string environmentId, string secret, out RECONMatchCheckpointData data, out string error)
        {
            data = null;
            error = null;
            try
            {
                if (Encoding.UTF8.GetByteCount(secret ?? string.Empty) < 32)
                    throw new InvalidOperationException("Checkpoint HMAC secret is missing or too short.");
                var envelope = JsonUtility.FromJson<RECONMatchCheckpointEnvelope>(envelopeJson);
                if (envelope == null || string.IsNullOrEmpty(envelope.Payload) ||
                    string.IsNullOrEmpty(envelope.Signature))
                    throw new InvalidDataException("Checkpoint envelope is incomplete.");
                string expected = Sign(envelope.Payload, secret);
                if (!FixedTimeEquals(expected, envelope.Signature))
                    throw new InvalidDataException("Checkpoint signature validation failed.");

                var parsed = JsonUtility.FromJson<RECONMatchCheckpointData>(envelope.Payload);
                if (parsed == null || parsed.SchemaVersion != CurrentSchemaVersion)
                    throw new InvalidDataException("Checkpoint schema version is unsupported.");
                if (!string.Equals(parsed.MatchId, matchId, StringComparison.Ordinal) ||
                    !string.Equals(parsed.EnvironmentId, environmentId, StringComparison.Ordinal))
                    throw new InvalidDataException("Checkpoint match or environment identity does not match this allocation.");
                long age = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - parsed.SavedAtUnixSeconds;
                if (age < 0 || age > MaximumCheckpointAgeSeconds)
                    throw new InvalidDataException("Checkpoint is outside the permitted recovery age.");
                if (parsed.Runtime.State != 1 && parsed.Runtime.State != 2)
                    throw new InvalidDataException("Only warmup or active matches can be recovered.");
                if (parsed.Players == null || parsed.Players.Length == 0 || parsed.Players.Length > 100)
                    throw new InvalidDataException("Checkpoint player roster is invalid.");
                data = parsed;
                return true;
            }
            catch (Exception exception)
            {
                error = exception.Message;
                return false;
            }
        }

        private static string GetPath(string matchId)
        {
            string root = Environment.GetEnvironmentVariable("RECON_CHECKPOINT_DIRECTORY");
            if (string.IsNullOrWhiteSpace(root))
                root = Path.Combine(Application.persistentDataPath, "RECON", "Checkpoints");
            var safe = new StringBuilder(matchId.Length);
            foreach (char c in matchId)
                safe.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_');
            return Path.Combine(root, safe + ".json");
        }

        private static string Sign(string payload, string secret)
        {
            // Derive a checkpoint-specific key so admission credentials and stored snapshots
            // do not use the same raw HMAC key for different message domains.
            byte[] masterKey = Encoding.UTF8.GetBytes(secret);
            byte[] checkpointKey;
            using (var derivation = new HMACSHA256(masterKey))
                checkpointKey = derivation.ComputeHash(Encoding.UTF8.GetBytes("RECON_MATCH_CHECKPOINT_V1"));
            using (var hmac = new HMACSHA256(checkpointKey))
                return Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes(payload)));
        }

        private static bool FixedTimeEquals(string left, string right)
        {
            byte[] a, b;
            try { a = Convert.FromBase64String(left); b = Convert.FromBase64String(right); }
            catch { return false; }
            if (a.Length != b.Length) return false;
            int difference = 0;
            for (int i = 0; i < a.Length; i++) difference |= a[i] ^ b[i];
            return difference == 0;
        }
    }

    /// <summary>Restores the saved match lifecycle onto newly spawned Ghosts exactly once.</summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(PredictedSimulationSystemGroup), OrderFirst = true)]
    public partial struct RECONServerMatchCheckpointRestoreSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<RECONMatchCheckpointControl>();

        public void OnUpdate(ref SystemState state)
        {
            if (!SystemAPI.TryGetSingleton<RECONMatchCheckpointControl>(out var control))
                return;

            if (control.RestorePending)
            {
                var query = SystemAPI.QueryBuilder()
                    .WithAll<RECONPlayerTag, RECONMatchRuntime>()
                    .Build();
                using var players = query.ToEntityArray(Allocator.Temp);
                if (players.Length > 0)
                {
                    foreach (var player in players)
                        state.EntityManager.SetComponentData(player, control.RestoredRuntime);
                    control.RestorePending = false;
                }
            }

            if (control.RestoreBarrierActive &&
                SystemAPI.TryGetSingletonBuffer<RECONMatchAdmissionEntry>(out var roster))
            {
                int expectedLivePlayers = 0;
                int reconnectedPlayers = 0;
                for (int i = 0; i < roster.Length; i++)
                {
                    var entry = roster[i];
                    if (!entry.IsAdmitted || !entry.HasRecoverySnapshot || entry.RecoveryWasEliminated)
                        continue;
                    expectedLivePlayers++;
                    if (entry.NetworkId > 0) reconnectedPlayers++;
                }

                long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                if (reconnectedPlayers >= expectedLivePlayers ||
                    now >= control.RestoreBarrierDeadlineUnixSeconds)
                    control.RestoreBarrierActive = false;
            }
            SystemAPI.SetSingleton(control);
        }
    }

    internal static class RECONMatchCheckpointRemoteWriteState
    {
        // ISystem is unmanaged; keep the asynchronous Task outside the system struct.
        public static Task Pending;
        public static bool PendingIsDelete;
    }

    /// <summary>Writes an authenticated server checkpoint every ten seconds during warmup/active play.</summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(SimulationSystemGroup), OrderLast = true)]
    [UpdateAfter(typeof(RECONServerPlayerRecoverySnapshotSystem))]
    public partial struct RECONServerMatchCheckpointSystem : ISystem
    {
        private const double SaveIntervalSeconds = 10.0;

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<RECONAdmissionRosterStatus>();
            state.RequireForUpdate<RECONMatchCheckpointControl>();
        }

        public void OnUpdate(ref SystemState state)
        {
            if (!SystemAPI.TryGetSingleton<RECONAdmissionRosterStatus>(out var rosterStatus) ||
                rosterStatus.State != 2 ||
                !SystemAPI.TryGetSingletonEntity<RECONMatchAdmissionConfig>(out var admissionEntity))
                return;

            var control = SystemAPI.GetSingleton<RECONMatchCheckpointControl>();
            double now = SystemAPI.Time.ElapsedTime;
            if (RECONMatchCheckpointRemoteWriteState.Pending != null)
            {
                if (!RECONMatchCheckpointRemoteWriteState.Pending.IsCompleted) return;
                bool remoteSucceeded = !RECONMatchCheckpointRemoteWriteState.Pending.IsFaulted &&
                    !RECONMatchCheckpointRemoteWriteState.Pending.IsCanceled;
                if (!remoteSucceeded)
                    UnityEngine.Debug.LogError("RECON external checkpoint operation failed: " +
                        RECONMatchCheckpointRemoteWriteState.Pending.Exception?.GetBaseException().Message);
                if (RECONMatchCheckpointRemoteWriteState.PendingIsDelete && remoteSucceeded)
                {
                    control.CompletionCheckpointDeleted = true;
                    SystemAPI.SetSingleton(control);
                }
                RECONMatchCheckpointRemoteWriteState.Pending = null;
                RECONMatchCheckpointRemoteWriteState.PendingIsDelete = false;
            }
            if (now - control.LastSaveElapsed < SaveIntervalSeconds) return;

            var query = SystemAPI.QueryBuilder()
                .WithAll<RECONPlayerTag, RECONMatchRuntime>()
                .Build();
            using var entities = query.ToEntityArray(Allocator.Temp);
            if (entities.Length == 0) return;

            RECONMatchRuntime runtime = state.EntityManager.GetComponentData<RECONMatchRuntime>(entities[0]);
            for (int i = 1; i < entities.Length; i++)
            {
                var candidate = state.EntityManager.GetComponentData<RECONMatchRuntime>(entities[i]);
                if (candidate.MatchSequence > runtime.MatchSequence ||
                    (candidate.MatchSequence == runtime.MatchSequence && candidate.State > runtime.State))
                    runtime = candidate;
            }
            if (runtime.State == 3)
            {
                if (!control.CompletionCheckpointDeleted &&
                    now - control.LastSaveElapsed >= SaveIntervalSeconds)
                {
                    string completedMatchId = Environment.GetEnvironmentVariable("MATCH_ID");
                    RECONMatchCheckpointStore.Delete(completedMatchId);
                    if (RECONMatchCheckpointRemoteStorage.IsConfigured)
                    {
                        RECONMatchCheckpointRemoteWriteState.PendingIsDelete = true;
                        RECONMatchCheckpointRemoteWriteState.Pending = RECONMatchCheckpointRemoteStorage.DeleteAsync(
                            completedMatchId, Environment.GetEnvironmentVariable("UNITY_ENVIRONMENT_ID"));
                    }
                    else
                    {
                        control.CompletionCheckpointDeleted = true;
                    }
                    control.LastSaveElapsed = now;
                    SystemAPI.SetSingleton(control);
                }
                return;
            }
            if (runtime.State != 1 && runtime.State != 2) return;

            var roster = state.EntityManager.GetBuffer<RECONMatchAdmissionEntry>(admissionEntity);
            var savedPlayers = new RECONMatchCheckpointPlayer[roster.Length];
            for (int i = 0; i < roster.Length; i++)
            {
                var entry = roster[i];
                savedPlayers[i] = new RECONMatchCheckpointPlayer
                {
                    UnityPlayerId = entry.UnityPlayerId.ToString(),
                    SquadId = entry.SquadId,
                    WasAdmitted = entry.IsAdmitted,
                    HasEverSpawned = entry.HasEverSpawned,
                    HasRecoverySnapshot = entry.HasRecoverySnapshot,
                    WasEliminated = entry.RecoveryWasEliminated,
                    Snapshot = entry.RecoverySnapshot
                };
            }

            string secret = Environment.GetEnvironmentVariable(RECONAdmissionCredentialVerifier.SecretEnvironmentVariable);
            string matchId = Environment.GetEnvironmentVariable("MATCH_ID");
            string environmentId = Environment.GetEnvironmentVariable("UNITY_ENVIRONMENT_ID");
            try
            {
                var checkpoint = new RECONMatchCheckpointData
                {
                    MatchId = matchId,
                    EnvironmentId = environmentId,
                    Sequence = ++control.Sequence,
                    Runtime = runtime,
                    Players = savedPlayers
                };
                RECONMatchCheckpointStore.Save(checkpoint, secret);
                if (RECONMatchCheckpointRemoteStorage.IsConfigured)
                {
                    string envelope = RECONMatchCheckpointStore.CreateSignedEnvelopeJson(checkpoint, secret);
                    RECONMatchCheckpointRemoteWriteState.Pending = RECONMatchCheckpointRemoteStorage.SaveEnvelopeAsync(
                        matchId, environmentId, checkpoint.Sequence, envelope);
                }
                control.LastSaveElapsed = now;
                SystemAPI.SetSingleton(control);
            }
            catch (Exception exception)
            {
                UnityEngine.Debug.LogError("RECON match checkpoint write failed: " + exception.Message);
            }
        }
    }
}

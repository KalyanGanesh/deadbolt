using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DeadBolt.Contracts;

namespace DeadBolt.Core;

/// <summary>
/// Append-only SHA-256 hash-chained local audit ledger stored as JSONL.
/// Any tampered or deleted line breaks verification of subsequent eventHash values.
/// </summary>
public sealed class AuditLogStore
{
    public static readonly string GenesisHash = new('0', 64);

    private readonly string _filePath;
    private readonly Lock _gate = new();
    private long _nextSeq;
    private string _tailHash = GenesisHash;
    private readonly List<AuditEventDto> _recent = [];
    private const int MaxRecent = 250;

    public AuditLogStore(string filePath)
    {
        _filePath = filePath;
        var dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }
        LoadTail();
    }

    public AuditEventDto Append(string actor, string source, string moduleId, string action, string result, JsonElement? details = null)
    {
        lock (_gate)
        {
            var seq = _nextSeq++;
            var id = Guid.NewGuid().ToString("D");
            var ts = DateTimeOffset.UtcNow.ToString("O");
            var prev = _tailHash;
            var hash = ComputeEventHash(id, seq, ts, actor, source, moduleId, action, result, prev);

            var evt = new AuditEventDto(id, seq, ts, actor, source, moduleId, action, result, details, prev, hash);
            var line = JsonSerializer.Serialize(evt, DeadBoltJsonContext.Default.AuditEventDto);
            File.AppendAllText(_filePath, line + Environment.NewLine, Encoding.UTF8);

            _tailHash = hash;
            _recent.Add(evt);
            if (_recent.Count > MaxRecent)
            {
                _recent.RemoveAt(0);
            }
            return evt;
        }
    }

    public AuditEventDto[] GetRecent(int limit = 100)
    {
        lock (_gate)
        {
            return _recent
                .TakeLast(Math.Clamp(limit, 1, MaxRecent))
                .Reverse()
                .ToArray();
        }
    }

    public static bool VerifyChain(IEnumerable<AuditEventDto> events)
    {
        var expectedPrev = GenesisHash;
        long expectedSeq = 0;
        foreach (var evt in events)
        {
            if (evt.Seq != expectedSeq) return false;
            if (!string.Equals(evt.PrevHash, expectedPrev, StringComparison.Ordinal)) return false;
            var computed = ComputeEventHash(
                evt.EventId, evt.Seq, evt.Timestamp, evt.Actor,
                evt.Source, evt.ModuleId, evt.Action, evt.Result, evt.PrevHash);
            if (!string.Equals(evt.EventHash, computed, StringComparison.Ordinal)) return false;
            expectedPrev = evt.EventHash;
            expectedSeq++;
        }
        return true;
    }

    public static string ComputeEventHash(
        string eventId, long seq, string timestamp, string actor,
        string source, string moduleId, string action, string result, string prevHash)
    {
        var canonical = $"{seq}|{eventId}|{timestamp}|{actor}|{source}|{moduleId}|{action}|{result}|{prevHash}";
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
        return Convert.ToHexStringLower(bytes);
    }

    private void LoadTail()
    {
        if (!File.Exists(_filePath)) return;
        foreach (var line in File.ReadLines(_filePath, Encoding.UTF8))
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var evt = JsonSerializer.Deserialize(line, DeadBoltJsonContext.Default.AuditEventDto);
            if (evt is null) continue;
            _nextSeq = evt.Seq + 1;
            _tailHash = evt.EventHash;
            _recent.Add(evt);
            if (_recent.Count > MaxRecent)
            {
                _recent.RemoveAt(0);
            }
        }
    }
}

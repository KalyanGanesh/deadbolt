import manifestData from '@contracts/module-manifest.json';
import type { AuditEvent, ModuleState, PinVerifyResult, ServiceStatus, TelemetryPoint } from './types';

declare global {
  interface Window {
    chrome?: {
      webview?: {
        postMessage: (msg: unknown) => void;
        addEventListener: (event: string, cb: (e: { data: unknown }) => void) => void;
      };
    };
  }
}

export const isWebViewHost = (): boolean =>
  typeof window !== 'undefined' && Boolean(window.chrome?.webview?.postMessage);

function fakeHash(seed: string): string {
  let h1 = 0xdeadbeef;
  let h2 = 0x41c6ce57;
  for (let i = 0; i < seed.length; i++) {
    const ch = seed.charCodeAt(i);
    h1 = Math.imul(h1 ^ ch, 2654435761);
    h2 = Math.imul(h2 ^ ch, 1597334677);
  }
  const part = (n: number) => (n >>> 0).toString(16).padStart(8, '0');
  return (part(h1) + part(h2) + part(h1 ^ h2) + part(h2 + h1)).repeat(2);
}

function nowTimeLabel(): string {
  const d = new Date();
  return d.toLocaleTimeString([], { hour12: false, minute: '2-digit', second: '2-digit' });
}

export function loadInitialModules(): ModuleState[] {
  return manifestData.modules.map((m) => ({
    id: m.id,
    name: m.name,
    description: m.description,
    category: m.category as ModuleState['category'],
    riskLevel: m.riskLevel as ModuleState['riskLevel'],
    requiresBiometric: m.requiresBiometric,
    userToggleable: m.userToggleable,
    enabled: Boolean(m.defaultEnabled || m.alwaysActive),
    alwaysActive: Boolean(m.alwaysActive),
    hasSafetyTimer: Boolean(m.hasSafetyTimer),
    phase: m.phase,
    status: m.status as ModuleState['status'],
    health: m.status === 'deferred' ? 'deferred' : m.defaultEnabled || m.alwaysActive ? 'healthy' : 'standby',
    actions: m.actions,
  }));
}

export function generateInitialTelemetry(points = 18): TelemetryPoint[] {
  const out: TelemetryPoint[] = [];
  const now = Date.now();
  let cpu = 14;
  let ram = 42;
  for (let i = points - 1; i >= 0; i--) {
    const t = new Date(now - i * 2000);
    cpu = Math.max(4, Math.min(82, cpu + (Math.random() - 0.48) * 10));
    ram = Math.max(28, Math.min(76, ram + (Math.random() - 0.5) * 3));
    out.push({
      time: t.toLocaleTimeString([], { hour12: false, minute: '2-digit', second: '2-digit' }),
      cpu: Number(cpu.toFixed(1)),
      ram: Number(ram.toFixed(1)),
      rx: Math.round(45 + Math.random() * 260),
      tx: Math.round(14 + Math.random() * 90),
    });
  }
  return out;
}

export function nextTelemetryPoint(prev: TelemetryPoint): TelemetryPoint {
  const cpu = Math.max(3, Math.min(88, prev.cpu + (Math.random() - 0.49) * 9));
  const ram = Math.max(26, Math.min(80, prev.ram + (Math.random() - 0.5) * 2.4));
  return {
    time: nowTimeLabel(),
    cpu: Number(cpu.toFixed(1)),
    ram: Number(ram.toFixed(1)),
    rx: Math.round(35 + Math.random() * 320),
    tx: Math.round(10 + Math.random() * 110),
  };
}

export function createInitialAuditLogs(): AuditEvent[] {
  const base = Date.now() - 1000 * 60 * 14;
  const rows: Array<Omit<AuditEvent, 'eventId' | 'seq' | 'prevHash' | 'eventHash'>> = [
    { timestamp: new Date(base).toISOString(), actor: 'system', source: 'service', moduleId: 'service_core', action: 'service_started', result: 'ok' },
    { timestamp: new Date(base + 4000).toISOString(), actor: 'system', source: 'watchdog', moduleId: 'service_core', action: 'watchdog_heartbeat_bound', result: 'ok' },
    { timestamp: new Date(base + 12000).toISOString(), actor: 'system', source: 'service', moduleId: 'tamper_protection', action: 'service_dacl_verified', result: 'ok' },
    { timestamp: new Date(base + 95000).toISOString(), actor: 'local-user', source: 'windows_ui', moduleId: 'command_crypto', action: 'ed25519_key_loaded', result: 'ok' },
    { timestamp: new Date(base + 240000).toISOString(), actor: 'cli-probe', source: 'cli', moduleId: 'tamper_protection', action: 'stop_without_recovery_code', result: 'denied' },
    { timestamp: new Date(base + 480000).toISOString(), actor: 'local-user', source: 'windows_ui', moduleId: 'audit_log', action: 'hash_chain_verified', result: 'ok' },
    { timestamp: new Date(base + 720000).toISOString(), actor: 'system', source: 'service', moduleId: 'system_monitor', action: 'ipc_telemetry_stream_attached', result: 'ok' },
  ];
  let prev = '0'.repeat(64);
  return rows
    .map((r, i) => {
      const eventHash = fakeHash(`${i}|${r.timestamp}|${r.action}|${prev}`);
      const evt: AuditEvent = {
        eventId: `00000000-0000-4000-8000-${String(i + 1).padStart(12, '0')}`,
        seq: i,
        ...r,
        prevHash: prev,
        eventHash,
      };
      prev = eventHash;
      return evt;
    })
    .reverse();
}

export function appendAuditEntry(
  existing: AuditEvent[],
  entry: Pick<AuditEvent, 'actor' | 'source' | 'moduleId' | 'action' | 'result'>,
): AuditEvent[] {
  const latest = existing[0];
  const seq = latest ? latest.seq + 1 : 0;
  const prevHash = latest ? latest.eventHash : '0'.repeat(64);
  const timestamp = new Date().toISOString();
  const eventHash = fakeHash(`${seq}|${timestamp}|${entry.action}|${prevHash}`);
  const next: AuditEvent = {
    eventId: crypto.randomUUID(),
    seq,
    timestamp,
    ...entry,
    prevHash,
    eventHash,
  };
  return [next, ...existing].slice(0, 100);
}

export function createInitialStatus(activeModules: number, uptimeSeconds: number): ServiceStatus {
  const hosted = isWebViewHost();
  return {
    serviceState: 'running',
    watchdogState: 'healthy',
    tamperProtection: true,
    engineVersion: '0.4.2',
    uiVersion: '0.4.2',
    deviceName: 'WORKSTATION-PC',
    deviceId: 'd8f12c9a-3b4e-4c11-9a20-deadb0170001',
    ipcConnected: true,
    mode: hosted ? 'live-ipc' : 'browser-simulator',
    supabasePaired: false,
    pinConfigured: true,
    pinLocked: false,
    activeModules,
    uptimeSeconds,
  };
}

// Local dev PIN simulator (default 1234). Matches DeadBolt.Core PinAuthService backoff.
const PIN_STORAGE_KEY = 'deadbolt.devPin.v1';
let simFailed = 0;
let simLockedUntil = 0;

export function getSimPin(): string {
  return localStorage.getItem(PIN_STORAGE_KEY) || '1234';
}

export function verifySimPin(pin: string): PinVerifyResult {
  const now = Date.now();
  if (simLockedUntil > now) {
    return {
      valid: false,
      failedAttempts: simFailed,
      retryAfterSeconds: Math.ceil((simLockedUntil - now) / 1000),
    };
  }
  if (pin === getSimPin()) {
    simFailed = 0;
    simLockedUntil = 0;
    return { valid: true, failedAttempts: 0, retryAfterSeconds: 0 };
  }
  simFailed += 1;
  const delay = simFailed < 3 ? 0 : Math.min(300, Math.pow(2, simFailed - 2) * 5);
  if (delay > 0) simLockedUntil = now + delay * 1000;
  return { valid: false, failedAttempts: simFailed, retryAfterSeconds: delay };
}

export function changeSimPin(currentPin: string, newPin: string): { ok: boolean; error?: string } {
  if (!/^\d{4}$/.test(newPin)) return { ok: false, error: 'PIN must be exactly 4 digits.' };
  const check = verifySimPin(currentPin);
  if (!check.valid) return { ok: false, error: check.retryAfterSeconds > 0 ? `Locked. Wait ${check.retryAfterSeconds}s.` : 'Current PIN is incorrect.' };
  localStorage.setItem(PIN_STORAGE_KEY, newPin);
  return { ok: true };
}

export interface SupabaseStatus {
  configured: boolean;
  signedIn: boolean;
  realtimeConnected: boolean;
  url?: string | null;
  userId?: string | null;
  email?: string | null;
  deviceId?: string | null;
  ed25519PublicKey?: string;
  lastSyncAtUtc?: string | null;
  lastError?: string | null;
}

export interface OtaCheckResult {
  checked: boolean;
  signatureValid: boolean;
  currentCoreVersion: string;
  currentUiVersion: string;
  latestUiVersion?: string | null;
  latestMsiVersion?: string | null;
  uiUpdateAvailable: boolean;
  msiUpdateAvailable: boolean;
  releaseNotesUrl?: string | null;
  message: string;
}

export async function callHostIpc<T>(method: string, params: Record<string, unknown> = {}): Promise<{ ok: boolean; result?: T; error?: string }> {
  if (!isWebViewHost()) {
    return { ok: false, error: 'IPC host not attached (browser preview mode).' };
  }
  const id = crypto.randomUUID();
  return new Promise((resolve) => {
    const timer = window.setTimeout(() => {
      window.chrome?.webview?.postMessage && resolve({ ok: false, error: `IPC timeout (${method})` });
    }, 15_000);

    const handler = (e: { data: unknown }) => {
      const msg = typeof e.data === 'string' ? (() => { try { return JSON.parse(e.data); } catch { return null; } })() : e.data;
      if (msg && typeof msg === 'object' && 'kind' in msg && msg.kind === 'response' && 'id' in msg && msg.id === id) {
        window.clearTimeout(timer);
        if (msg.ok) resolve({ ok: true, result: msg.result as T });
        else resolve({ ok: false, error: msg.error?.message || 'IPC call rejected.' });
      }
    };
    window.chrome!.webview!.addEventListener('message', handler);
    window.chrome!.webview!.postMessage({ kind: 'request', id, method, params });
  });
}

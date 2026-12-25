import {
  Activity,
  Cpu,
  HardDrive,
  Lock,
  Settings,
  ShieldCheck,
  Wifi,
} from 'lucide-react';
import { CpuRamChart, NetworkBarChart } from '@/components/charts/TelemetryCharts';
import { DbBadge, DbButton, DbCard, DbMotionPanel } from '@/components/ui/primitives';
import { useThemePrefs } from '@/lib/themeContext';
import type { AppPage, AuditEvent, ModuleState, ServiceStatus, TelemetryPoint } from '@/lib/types';
import { truncateHash } from '@/lib/utils';

export function OverviewPage({
  status,
  modules,
  telemetry,
  logs,
  onNavigate,
}: {
  status: ServiceStatus;
  modules: ModuleState[];
  telemetry: TelemetryPoint[];
  logs: AuditEvent[];
  onNavigate: (p: AppPage) => void;
}) {
  const { prefs } = useThemePrefs();
  const latest = telemetry[telemetry.length - 1] ?? { cpu: 0, ram: 0, rx: 0, tx: 0 };
  const deferredCount = modules.filter((m) => m.status === 'deferred').length;
  const activeCount = modules.filter((m) => m.enabled).length;

  return (
    <DbMotionPanel className="space-y-4">
      {/* Header */}
      <div className="flex flex-wrap items-end justify-between gap-3">
        <div>
          <h1 className="db-heading text-xl font-bold md:text-2xl">Security Overview</h1>
          <p className="mt-1 text-xs text-[var(--db-fg-muted)]">
            Headless .NET 10 Native AOT engine + mutual-heartbeat Watchdog · ACL Named Pipe IPC
          </p>
        </div>
        <div className="flex gap-2">
          <DbButton variant="outline" size="sm" onClick={() => onNavigate('modules')}>
            Manage Modules ({activeCount}/{modules.length - deferredCount})
          </DbButton>
          <DbButton variant="primary" size="sm" onClick={() => onNavigate('settings')}>
            <Settings className="h-3.5 w-3.5" />
            Updates &amp; Settings
          </DbButton>
        </div>
      </div>

      {/* KPI Strip */}
      <div className="grid grid-cols-1 gap-[var(--db-gap)] sm:grid-cols-2 lg:grid-cols-4">
        <DbCard>
          <div className="flex items-center justify-between text-xs text-[var(--db-fg-muted)]">
            <span>Protection State</span>
            <ShieldCheck className="h-4 w-4 text-[var(--db-ok)]" />
          </div>
          <div className="db-heading mt-2 text-xl font-bold text-[var(--db-ok)]">Protected</div>
          <div className="mt-1 flex items-center gap-1.5 text-[11px] text-[var(--db-fg-muted)]">
            <Lock className="h-3 w-3" /> Tamper DACL armed
          </div>
        </DbCard>

        <DbCard>
          <div className="flex items-center justify-between text-xs text-[var(--db-fg-muted)]">
            <span>CPU Usage (Live)</span>
            <Cpu className="h-4 w-4 text-[var(--db-accent)]" />
          </div>
          <div className="db-heading mt-2 text-xl font-bold tabular-nums">{latest.cpu.toFixed(1)}%</div>
          <div className="mt-1 text-[11px] text-[var(--db-fg-muted)]">Low-overhead headless worker</div>
        </DbCard>

        <DbCard>
          <div className="flex items-center justify-between text-xs text-[var(--db-fg-muted)]">
            <span>Memory Usage</span>
            <HardDrive className="h-4 w-4 text-[var(--db-accent-2)]" />
          </div>
          <div className="db-heading mt-2 text-xl font-bold tabular-nums">{latest.ram.toFixed(1)}%</div>
          <div className="mt-1 text-[11px] text-[var(--db-fg-muted)]">Active IAppModule host</div>
        </DbCard>

        <DbCard>
          <div className="flex items-center justify-between text-xs text-[var(--db-fg-muted)]">
            <span>Network Relay</span>
            <Wifi className="h-4 w-4 text-[var(--db-warn)]" />
          </div>
          <div className="db-heading mt-2 text-xl font-bold tabular-nums">
            {latest.rx} / {latest.tx} <span className="text-xs font-normal text-[var(--db-fg-muted)]">KB/s</span>
          </div>
          <div className="mt-1 text-[11px] text-[var(--db-fg-muted)]">
            Supabase Realtime: {status.supabasePaired ? 'Paired' : 'Phase 2 Ready'}
          </div>
        </DbCard>
      </div>

      {/* Live Recharts Graphs */}
      <div className="grid grid-cols-1 gap-[var(--db-gap)] lg:grid-cols-2">
        <DbCard>
          <div className="mb-3 flex items-center justify-between">
            <div>
              <h2 className="db-heading text-sm font-semibold">CPU &amp; Memory Utilization</h2>
              <p className="text-[11px] text-[var(--db-fg-muted)]">Real-time simulated telemetry (2s interval)</p>
            </div>
            <DbBadge tone="accent">
              <Activity className="h-3 w-3" /> Live
            </DbBadge>
          </div>
          <CpuRamChart data={telemetry} preset={prefs.preset} />
        </DbCard>

        <DbCard>
          <div className="mb-3 flex items-center justify-between">
            <div>
              <h2 className="db-heading text-sm font-semibold">Network Throughput</h2>
              <p className="text-[11px] text-[var(--db-fg-muted)]">Downlink &amp; uplink KB/s</p>
            </div>
            <DbBadge tone="ok">Encrypted</DbBadge>
          </div>
          <NetworkBarChart data={telemetry} preset={prefs.preset} />
        </DbCard>
      </div>

      {/* Recent Hash-Chained Audit Log */}
      <DbCard>
        <div className="mb-3 flex items-center justify-between">
          <div>
            <h2 className="db-heading text-sm font-semibold">Recent Hash-Chained Audit Events</h2>
            <p className="text-[11px] text-[var(--db-fg-muted)]">Tamper-evident SHA-256 ledger</p>
          </div>
          <DbButton size="sm" variant="ghost" onClick={() => onNavigate('audit')}>
            View All ({logs.length})
          </DbButton>
        </div>

        <div className="db-table-wrapper" tabIndex={0} role="region" aria-label="Recent audit events">
          <table>
            <thead>
              <tr className="border-b border-[var(--db-border)] text-left text-[11px] uppercase tracking-wider text-[var(--db-fg-muted)]">
                <th className="px-2 py-2">Seq</th>
                <th className="px-2 py-2">Source</th>
                <th className="px-2 py-2">Module</th>
                <th className="px-2 py-2">Action</th>
                <th className="px-2 py-2">Result</th>
                <th className="px-2 py-2">Hash</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-[var(--db-border)] text-xs">
              {logs.slice(0, 5).map((evt) => (
                <tr key={evt.eventId} className="hover:bg-[var(--db-surface-muted)]">
                  <td data-label="Seq" className="px-2 py-2 font-mono tabular-nums">#{evt.seq}</td>
                  <td data-label="Source" className="px-2 py-2">{evt.source}</td>
                  <td data-label="Module" className="px-2 py-2 font-mono text-[11px]">{evt.moduleId}</td>
                  <td data-label="Action" className="px-2 py-2">{evt.action}</td>
                  <td data-label="Result" className="px-2 py-2">
                    <DbBadge tone={evt.result === 'ok' ? 'ok' : evt.result === 'denied' ? 'warn' : 'alert'}>
                      {evt.result}
                    </DbBadge>
                  </td>
                  <td data-label="Hash" className="px-2 py-2 font-mono text-[11px] text-[var(--db-fg-muted)]">
                    {truncateHash(evt.eventHash, 8)}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </DbCard>
    </DbMotionPanel>
  );
}

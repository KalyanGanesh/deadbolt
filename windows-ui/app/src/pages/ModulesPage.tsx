import { useMemo, useState } from 'react';
import { Clock, Fingerprint, KeyRound, Lock, Search, Shield, ShieldCheck } from 'lucide-react';
import { DbBadge, DbButton, DbCard, DbMotionPanel, DbSwitch } from '@/components/ui/primitives';
import type { ModuleState } from '@/lib/types';

const CATEGORIES: Array<{ id: string; label: string }> = [
  { id: 'all', label: 'All' },
  { id: 'foundation', label: 'Foundation' },
  { id: 'emergency', label: 'Emergency Exit' },
  { id: 'core', label: 'Core' },
  { id: 'extra_security', label: 'Extra Security' },
  { id: 'rich_extras', label: 'Rich Extras' },
  { id: 'deferred', label: 'Deferred (Hooks)' },
];

export function ModulesPage({
  modules,
  onToggle,
}: {
  modules: ModuleState[];
  onToggle: (id: string, enabled: boolean) => void;
}) {
  const [category, setCategory] = useState('all');
  const [query, setQuery] = useState('');

  const filtered = useMemo(() => {
    return modules.filter((m) => {
      if (category !== 'all' && m.category !== category) return false;
      if (query.trim()) {
        const q = query.toLowerCase();
        return (
          m.name.toLowerCase().includes(q) ||
          m.id.toLowerCase().includes(q) ||
          m.description.toLowerCase().includes(q)
        );
      }
      return true;
    });
  }, [modules, category, query]);

  const activeList = filtered.filter((m) => m.status !== 'deferred');
  const deferredList = filtered.filter((m) => m.status === 'deferred');

  return (
    <DbMotionPanel className="space-y-4">
      <div className="flex flex-wrap items-end justify-between gap-3">
        <div>
          <h1 className="db-heading text-xl font-bold md:text-2xl">IAppModule Registry</h1>
          <p className="mt-1 text-xs text-[var(--db-fg-muted)]">
            Loaded from locked <code>contracts/module-manifest.json</code> · {modules.length} total plugins
          </p>
        </div>
        <div className="relative w-full sm:w-64">
          <Search className="pointer-events-none absolute left-2.5 top-2.5 h-4 w-4 text-[var(--db-fg-muted)]" />
          <input
            type="search"
            value={query}
            onChange={(e) => setQuery(e.target.value)}
            placeholder="Search modules..."
            className="w-full border border-[var(--db-border)] bg-[var(--db-surface)] py-2 pl-8 pr-3 text-xs text-[var(--db-fg)] rounded-[var(--db-radius-sm)] focus:border-[var(--db-accent)] focus:outline-none"
          />
        </div>
      </div>

      {/* Category chips */}
      <div className="flex flex-wrap gap-1.5">
        {CATEGORIES.map((c) => (
          <DbButton
            key={c.id}
            size="sm"
            variant={category === c.id ? 'primary' : 'outline'}
            onClick={() => setCategory(c.id)}
          >
            {c.label}
          </DbButton>
        ))}
      </div>

      {/* Emergency Exit Safeguards Status Bar (Always Active) */}
      <DbCard accent className="flex flex-wrap items-center justify-between gap-3">
        <div className="flex items-start gap-2.5">
          <ShieldCheck className="mt-0.5 h-5 w-5 shrink-0 text-[var(--db-ok)]" />
          <div>
            <div className="db-heading text-sm font-semibold">Emergency Exit Safeguards — Always Active</div>
            <div className="mt-0.5 text-xs text-[var(--db-fg-muted)]">
              Hotkey <code className="text-[var(--db-accent)]">Ctrl+Alt+Shift+U</code> · Max Input Block 5m · Max Alarm 10m · Safe Mode Bypass Enabled
            </div>
          </div>
        </div>
        <div className="flex flex-wrap gap-1.5">
          <DbBadge tone="ok"><KeyRound className="h-3 w-3" /> Offline TOTP</DbBadge>
          <DbBadge tone="accent">BLE Offline Unlock</DbBadge>
          <DbBadge tone="warn">10 Recovery Codes</DbBadge>
        </div>
      </DbCard>

      {/* Active / Planned Modules */}
      <div className="grid grid-cols-1 gap-[var(--db-gap)] md:grid-cols-2 xl:grid-cols-3">
        {activeList.map((m) => (
          <DbCard key={m.id} className="flex flex-col justify-between gap-3">
            <div>
              <div className="flex items-start justify-between gap-2">
                <div className="min-w-0">
                  <h2 className="db-heading truncate text-sm font-semibold">{m.name}</h2>
                  <div className="font-mono text-[10px] text-[var(--db-fg-muted)]">{m.id}</div>
                </div>
                <DbSwitch
                  checked={m.enabled}
                  disabled={!m.userToggleable || m.alwaysActive}
                  onCheckedChange={(v) => onToggle(m.id, v)}
                  ariaLabel={`Toggle ${m.name}`}
                />
              </div>
              <p className="mt-2 text-xs leading-relaxed text-[var(--db-fg-muted)]">{m.description}</p>
            </div>

            <div className="flex flex-wrap items-center gap-1.5 border-t border-[var(--db-border)] pt-2.5">
              <DbBadge tone={m.status === 'active' ? 'ok' : 'neutral'}>
                {m.status === 'active' ? 'Active' : `Phase ${m.phase}`}
              </DbBadge>
              <DbBadge tone={m.riskLevel === 'critical' ? 'alert' : m.riskLevel === 'high' ? 'warn' : 'neutral'}>
                <Shield className="h-3 w-3" /> {m.riskLevel}
              </DbBadge>
              {m.requiresBiometric && (
                <DbBadge tone="accent">
                  <Fingerprint className="h-3 w-3" /> Biometric
                </DbBadge>
              )}
              {m.hasSafetyTimer && (
                <DbBadge tone="warn">
                  <Clock className="h-3 w-3" /> Safety Timer
                </DbBadge>
              )}
              {m.alwaysActive && (
                <DbBadge tone="ok">
                  <Lock className="h-3 w-3" /> Always On
                </DbBadge>
              )}
            </div>
          </DbCard>
        ))}
      </div>

      {/* Deferred Reserved Hooks */}
      {deferredList.length > 0 && (
        <div className="space-y-2.5 pt-2">
          <h2 className="db-heading text-sm font-semibold text-[var(--db-fg-muted)]">
            Deferred — Reserved Hooks Only (Not Implemented)
          </h2>
          <div className="grid grid-cols-1 gap-[var(--db-gap)] md:grid-cols-2">
            {deferredList.map((m) => (
              <DbCard key={m.id} className="opacity-75">
                <div className="flex items-start justify-between gap-2">
                  <div>
                    <h3 className="db-heading text-sm font-semibold">{m.name}</h3>
                    <div className="font-mono text-[10px] text-[var(--db-fg-muted)]">{m.id}</div>
                  </div>
                  <DbBadge tone="neutral">Reserved Hook</DbBadge>
                </div>
                <p className="mt-1.5 text-xs text-[var(--db-fg-muted)]">{m.description}</p>
              </DbCard>
            ))}
          </div>
        </div>
      )}
    </DbMotionPanel>
  );
}

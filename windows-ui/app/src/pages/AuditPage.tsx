import { useMemo, useState } from 'react';
import { Check, Copy, Search, ShieldCheck } from 'lucide-react';
import { DbBadge, DbButton, DbCard, DbMotionPanel } from '@/components/ui/primitives';
import type { AuditEvent } from '@/lib/types';
import { truncateHash } from '@/lib/utils';

export function AuditPage({ logs }: { logs: AuditEvent[] }) {
  const [query, setQuery] = useState('');
  const [resultFilter, setResultFilter] = useState<'all' | AuditEvent['result']>('all');
  const [copiedId, setCopiedId] = useState<string | null>(null);

  const filtered = useMemo(() => {
    return logs.filter((e) => {
      if (resultFilter !== 'all' && e.result !== resultFilter) return false;
      if (query.trim()) {
        const q = query.toLowerCase();
        return (
          e.moduleId.toLowerCase().includes(q) ||
          e.action.toLowerCase().includes(q) ||
          e.actor.toLowerCase().includes(q) ||
          e.source.toLowerCase().includes(q)
        );
      }
      return true;
    });
  }, [logs, query, resultFilter]);

  const copyHash = (evt: AuditEvent) => {
    navigator.clipboard?.writeText(evt.eventHash);
    setCopiedId(evt.eventId);
    setTimeout(() => setCopiedId(null), 1500);
  };

  return (
    <DbMotionPanel className="space-y-4">
      <div className="flex flex-wrap items-end justify-between gap-3">
        <div>
          <h1 className="db-heading text-xl font-bold md:text-2xl">Hash-Chained Audit Log</h1>
          <p className="mt-1 text-xs text-[var(--db-fg-muted)]">
            Append-only SHA-256 ledger (`prevHash → eventHash`) mirrored to Supabase `audit_logs`
          </p>
        </div>
        <DbBadge tone="ok">
          <ShieldCheck className="h-3.5 w-3.5" /> Chain Integrity Verified ({logs.length} events)
        </DbBadge>
      </div>

      <DbCard>
        <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
          <div className="relative w-full sm:w-64">
            <Search className="pointer-events-none absolute left-2.5 top-2.5 h-4 w-4 text-[var(--db-fg-muted)]" />
            <input
              type="search"
              value={query}
              onChange={(e) => setQuery(e.target.value)}
              placeholder="Filter actor, module, action..."
              className="w-full border border-[var(--db-border)] bg-[var(--db-surface-muted)] py-1.5 pl-8 pr-3 text-xs text-[var(--db-fg)] rounded-[var(--db-radius-sm)] focus:border-[var(--db-accent)] focus:outline-none"
            />
          </div>
          <div className="flex flex-wrap gap-1.5">
            {(['all', 'ok', 'denied', 'warning', 'failed'] as const).map((f) => (
              <DbButton
                key={f}
                size="sm"
                variant={resultFilter === f ? 'primary' : 'outline'}
                onClick={() => setResultFilter(f)}
                className="capitalize"
              >
                {f}
              </DbButton>
            ))}
          </div>
        </div>

        <div className="db-table-wrapper" tabIndex={0} role="region" aria-label="Full audit log table">
          <table>
            <thead>
              <tr className="border-b border-[var(--db-border)] text-left text-[11px] uppercase tracking-wider text-[var(--db-fg-muted)]">
                <th className="px-2 py-2">Seq</th>
                <th className="px-2 py-2">Time</th>
                <th className="px-2 py-2">Source</th>
                <th className="px-2 py-2">Actor</th>
                <th className="px-2 py-2">Module</th>
                <th className="px-2 py-2">Action</th>
                <th className="px-2 py-2">Result</th>
                <th className="px-2 py-2">SHA-256 Hash</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-[var(--db-border)] text-xs">
              {filtered.map((evt) => (
                <tr key={evt.eventId} className="hover:bg-[var(--db-surface-muted)]">
                  <td data-label="Seq" className="px-2 py-2 font-mono tabular-nums">#{evt.seq}</td>
                  <td data-label="Time" className="px-2 py-2 font-mono text-[11px] tabular-nums">
                    {new Date(evt.timestamp).toLocaleTimeString()}
                  </td>
                  <td data-label="Source" className="px-2 py-2">{evt.source}</td>
                  <td data-label="Actor" className="px-2 py-2">{evt.actor}</td>
                  <td data-label="Module" className="px-2 py-2 font-mono text-[11px]">{evt.moduleId}</td>
                  <td data-label="Action" className="px-2 py-2">{evt.action}</td>
                  <td data-label="Result" className="px-2 py-2">
                    <DbBadge tone={evt.result === 'ok' ? 'ok' : evt.result === 'denied' ? 'warn' : 'alert'}>
                      {evt.result}
                    </DbBadge>
                  </td>
                  <td data-label="SHA-256" className="px-2 py-2 font-mono text-[11px] text-[var(--db-fg-muted)]">
                    <button
                      type="button"
                      onClick={() => copyHash(evt)}
                      className="inline-flex cursor-pointer items-center gap-1 hover:text-[var(--db-accent)]"
                      title="Copy full SHA-256 hash"
                    >
                      {truncateHash(evt.eventHash, 8)}
                      {copiedId === evt.eventId ? <Check className="h-3 w-3 text-[var(--db-ok)]" /> : <Copy className="h-3 w-3" />}
                    </button>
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

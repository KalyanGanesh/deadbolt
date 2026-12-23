import { useState } from 'react';
import { Check, DownloadCloud, KeyRound, PackageCheck, RefreshCw, ShieldAlert } from 'lucide-react';
import { DbBadge, DbButton, DbCard, DbMotionPanel } from '@/components/ui/primitives';
import { callHostIpc, changeSimPin, isWebViewHost, type OtaCheckResult } from '@/lib/ipcClient';
import type { ServiceStatus } from '@/lib/types';

export function SettingsPage({
  status,
  onPinChanged,
}: {
  status: ServiceStatus;
  onPinChanged: () => void;
}) {
  const [currentPin, setCurrentPin] = useState('');
  const [newPin, setNewPin] = useState('');
  const [msg, setMsg] = useState<{ ok: boolean; text: string } | null>(null);
  const [otaBusy, setOtaBusy] = useState(false);
  const [otaResult, setOtaResult] = useState<OtaCheckResult | null>(null);
  const [otaMsg, setOtaMsg] = useState<{ ok: boolean; text: string } | null>(null);

  const handleCheckOta = async () => {
    setOtaBusy(true);
    setOtaMsg(null);
    if (isWebViewHost()) {
      const res = await callHostIpc<OtaCheckResult>('ota_check');
      setOtaBusy(false);
      if (res.ok && res.result) {
        setOtaResult(res.result);
        setOtaMsg({ ok: res.result.signatureValid, text: res.result.message });
      } else {
        setOtaMsg({ ok: false, text: res.error || 'OTA check failed.' });
      }
      return;
    }
    try {
      const resp = await fetch('https://github.com/KalyanGanesh/deadbolt/releases/latest/download/manifest.json');
      if (!resp.ok) throw new Error(`HTTP ${resp.status}`);
      const m = await resp.json();
      const uiVer = m.artifacts?.find((a: { kind: string }) => a.kind === 'windows_ui_patch')?.version ?? null;
      const msiVer = m.artifacts?.find((a: { kind: string }) => a.kind === 'windows_msi')?.version ?? null;
      setOtaResult({
        checked: true,
        signatureValid: Boolean(m.ed25519Signature),
        currentCoreVersion: status.engineVersion,
        currentUiVersion: status.uiVersion,
        latestUiVersion: uiVer,
        latestMsiVersion: msiVer,
        uiUpdateAvailable: Boolean(uiVer && uiVer !== status.uiVersion),
        msiUpdateAvailable: Boolean(msiVer && msiVer !== status.engineVersion),
        releaseNotesUrl: m.releaseNotesUrl ?? null,
        message: `Latest release manifest fetched (UI: ${uiVer ?? '—'}, MSI: ${msiVer ?? '—'}). Run inside DeadBolt Panel for full Ed25519 atomic swap.`,
      });
      setOtaMsg({ ok: true, text: `Fetched manifest (UI: ${uiVer ?? '—'}, MSI: ${msiVer ?? '—'}).` });
    } catch (err) {
      setOtaMsg({ ok: false, text: err instanceof Error ? err.message : 'Could not fetch release manifest.' });
    } finally {
      setOtaBusy(false);
    }
  };

  const handleApplyUiPatch = async () => {
    setOtaBusy(true);
    const res = await callHostIpc<{ ok: boolean; message: string }>('ota_apply_ui_patch');
    setOtaBusy(false);
    if (res.ok && res.result) {
      setOtaMsg({ ok: res.result.ok, text: res.result.message });
    } else {
      setOtaMsg({ ok: false, text: res.error || 'Could not apply UI patch.' });
    }
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (isWebViewHost()) {
      const ipc = await callHostIpc('pin_change', { currentPin, newPin });
      if (ipc.ok) {
        setMsg({ ok: true, text: '4-digit App PIN updated in Windows Service (DPAPI + PBKDF2-SHA256).' });
        setCurrentPin('');
        setNewPin('');
        onPinChanged();
      } else {
        setMsg({ ok: false, text: ipc.error || 'Could not update PIN.' });
      }
      return;
    }
    const res = changeSimPin(currentPin, newPin);
    if (res.ok) {
      setMsg({ ok: true, text: '4-digit App PIN updated (preview simulator).' });
      setCurrentPin('');
      setNewPin('');
      onPinChanged();
    } else {
      setMsg({ ok: false, text: res.error || 'Could not update PIN.' });
    }
  };

  return (
    <DbMotionPanel className="space-y-4">
      <div>
        <h1 className="db-heading text-xl font-bold md:text-2xl">Settings &amp; Security</h1>
        <p className="mt-1 text-xs text-[var(--db-fg-muted)]">
          Control Panel PIN protection, Named Pipe IPC status, and UI hot-patch OTA details.
        </p>
      </div>

      <div className="grid grid-cols-1 gap-[var(--db-gap)] lg:grid-cols-2">
        <DbCard>
          <h2 className="db-heading flex items-center gap-2 text-sm font-semibold">
            <KeyRound className="h-4 w-4 text-[var(--db-accent)]" />
            Change 4-Digit App PIN
          </h2>
          <p className="mt-1 text-xs text-[var(--db-fg-muted)]">
            Default dev PIN is <code>1234</code>. Resettable via Supabase email link.
          </p>

          <form onSubmit={handleSubmit} className="mt-4 space-y-3">
            <label className="block text-xs text-[var(--db-fg-muted)]">
              Current PIN
              <input
                type="password"
                inputMode="numeric"
                maxLength={4}
                required
                value={currentPin}
                onChange={(e) => setCurrentPin(e.target.value.replace(/\D/g, '').slice(0, 4))}
                className="mt-1 w-full border border-[var(--db-border)] bg-[var(--db-surface-muted)] px-3 py-2 font-mono text-sm text-[var(--db-fg)] rounded-[var(--db-radius-sm)] focus:border-[var(--db-accent)] focus:outline-none"
              />
            </label>
            <label className="block text-xs text-[var(--db-fg-muted)]">
              New 4-Digit PIN
              <input
                type="password"
                inputMode="numeric"
                maxLength={4}
                required
                value={newPin}
                onChange={(e) => setNewPin(e.target.value.replace(/\D/g, '').slice(0, 4))}
                className="mt-1 w-full border border-[var(--db-border)] bg-[var(--db-surface-muted)] px-3 py-2 font-mono text-sm text-[var(--db-fg)] rounded-[var(--db-radius-sm)] focus:border-[var(--db-accent)] focus:outline-none"
              />
            </label>

            {msg && (
              <div className="flex items-center gap-1.5 text-xs" style={{ color: msg.ok ? 'var(--db-ok)' : 'var(--db-warn)' }}>
                {msg.ok ? <Check className="h-3.5 w-3.5" /> : <ShieldAlert className="h-3.5 w-3.5" />}
                {msg.text}
              </div>
            )}

            <DbButton type="submit" variant="primary">Update App PIN</DbButton>
          </form>
        </DbCard>

        <DbCard className="space-y-3">
          <h2 className="db-heading flex items-center gap-2 text-sm font-semibold">
            <PackageCheck className="h-4 w-4 text-[var(--db-accent)]" />
            Runtime &amp; OTA Hot-Patch Info
          </h2>
          <div className="divide-y divide-[var(--db-border)] text-xs">
            <div className="flex justify-between py-2">
              <span className="text-[var(--db-fg-muted)]">Windows Engine Version</span>
              <span className="font-mono">{status.engineVersion} (.NET 10 Native AOT)</span>
            </div>
            <div className="flex justify-between py-2">
              <span className="text-[var(--db-fg-muted)]">UI Bundle Version</span>
              <span className="font-mono">{status.uiVersion} (Ed25519 hot-patch ready)</span>
            </div>
            <div className="flex justify-between py-2">
              <span className="text-[var(--db-fg-muted)]">IPC Transport</span>
              <DbBadge tone="ok">{status.mode === 'live-ipc' ? 'Named Pipe ACL' : 'Browser Simulator'}</DbBadge>
            </div>
            <div className="flex justify-between py-2">
              <span className="text-[var(--db-fg-muted)]">Tamper Protection</span>
              <DbBadge tone="accent">{status.tamperProtection ? 'DACL + Watchdog' : 'Off'}</DbBadge>
            </div>
            <div className="flex justify-between py-2">
              <span className="text-[var(--db-fg-muted)]">No-Red-Glow Policy</span>
              <DbBadge tone="ok">Enforced</DbBadge>
            </div>
          </div>

          <div className="flex flex-wrap gap-2 pt-2">
            <DbButton type="button" variant="primary" onClick={handleCheckOta} disabled={otaBusy}>
              <RefreshCw className="h-3.5 w-3.5" /> {otaBusy ? 'Checking…' : 'Check for Updates'}
            </DbButton>
            {otaResult?.uiUpdateAvailable && isWebViewHost() && (
              <DbButton type="button" variant="ghost" onClick={handleApplyUiPatch} disabled={otaBusy}>
                <DownloadCloud className="h-3.5 w-3.5" /> Apply UI Patch v{otaResult.latestUiVersion}
              </DbButton>
            )}
          </div>
          {otaMsg && (
            <div className="flex items-center gap-1.5 text-xs" style={{ color: otaMsg.ok ? 'var(--db-ok)' : 'var(--db-warn)' }}>
              {otaMsg.ok ? <Check className="h-3.5 w-3.5 shrink-0" /> : <ShieldAlert className="h-3.5 w-3.5 shrink-0" />}
              <span>{otaMsg.text}</span>
            </div>
          )}
        </DbCard>
      </div>
    </DbMotionPanel>
  );
}

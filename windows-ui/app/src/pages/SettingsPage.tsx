import { useEffect, useState } from 'react';
import { Check, DownloadCloud, KeyRound, LayoutGrid, PackageCheck, RefreshCw, Server, ShieldAlert } from 'lucide-react';
import { DbBadge, DbButton, DbCard, DbMotionPanel } from '@/components/ui/primitives';
import { callHostIpc, changeSimPin, isWebViewHost, type OtaCheckResult } from '@/lib/ipcClient';
import { useThemePrefs } from '@/lib/themeContext';
import type { CardDensity, ServiceStatus } from '@/lib/types';

const DEFAULT_LOCAL_SERVER = 'http://127.0.0.1:8787';
const SERVER_STORAGE_KEY = 'deadbolt.localUpdateServerUrl';

export function SettingsPage({
  status,
  onPinChanged,
}: {
  status: ServiceStatus;
  onPinChanged: () => void;
}) {
  const { prefs, updatePrefs } = useThemePrefs();
  const [currentPin, setCurrentPin] = useState('');
  const [newPin, setNewPin] = useState('');
  const [msg, setMsg] = useState<{ ok: boolean; text: string } | null>(null);
  const [serverUrl, setServerUrl] = useState(() => localStorage.getItem(SERVER_STORAGE_KEY) || DEFAULT_LOCAL_SERVER);
  const [otaBusy, setOtaBusy] = useState(false);
  const [otaResult, setOtaResult] = useState<OtaCheckResult | null>(null);
  const [otaMsg, setOtaMsg] = useState<{ ok: boolean; text: string } | null>(null);

  useEffect(() => {
    if (!isWebViewHost()) return;
    void callHostIpc<{ serverUrl: string }>('ota_get_config').then((res) => {
      if (res.ok && res.result?.serverUrl) {
        setServerUrl(res.result.serverUrl);
        localStorage.setItem(SERVER_STORAGE_KEY, res.result.serverUrl);
      }
    });
  }, []);

  const handleSaveServerUrl = async () => {
    const clean = serverUrl.trim().replace(/\/+$/, '');
    localStorage.setItem(SERVER_STORAGE_KEY, clean);
    if (isWebViewHost()) {
      const res = await callHostIpc<{ serverUrl: string }>('ota_set_server_url', { serverUrl: clean });
      if (res.ok && res.result) {
        setServerUrl(res.result.serverUrl);
        setOtaMsg({ ok: true, text: `Saved local update server: ${res.result.serverUrl}` });
      } else {
        setOtaMsg({ ok: false, text: res.error || 'Could not save update server URL.' });
      }
      return;
    }
    setOtaMsg({ ok: true, text: `Saved local update server URL (preview): ${clean}` });
  };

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
        setOtaMsg({ ok: false, text: res.error || 'Local update check failed.' });
      }
      return;
    }
    try {
      const clean = serverUrl.trim().replace(/\/+$/, '');
      const resp = await fetch(`${clean}/manifest.json`);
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
        message: `Local manifest fetched (UI: ${uiVer ?? '—'}, MSI: ${msiVer ?? '—'}). Run inside DeadBolt Panel for full Ed25519 install.`,
      });
      setOtaMsg({ ok: true, text: `Local manifest fetched (UI: ${uiVer ?? '—'}, MSI: ${msiVer ?? '—'}).` });
    } catch (err) {
      setOtaMsg({
        ok: false,
        text: `Cannot reach local update server (${serverUrl}). Start it with local-update-server\\start-local-updater.ps1. (${err instanceof Error ? err.message : 'offline'})`,
      });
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

  const handleApplyMsiUpdate = async () => {
    setOtaBusy(true);
    const res = await callHostIpc<{ ok: boolean; message: string }>('ota_apply_msi_update');
    setOtaBusy(false);
    if (res.ok && res.result) {
      setOtaMsg({ ok: res.result.ok, text: res.result.message });
    } else {
      setOtaMsg({ ok: false, text: res.error || 'Could not launch MSI update.' });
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
        <h1 className="db-heading text-xl font-bold md:text-2xl">Settings &amp; Local Updater</h1>
        <p className="mt-1 text-xs text-[var(--db-fg-muted)]">
          Control Panel PIN protection, Frost Glass layout preferences, and local-only Ed25519 update server.
        </p>
      </div>

      <div className="grid grid-cols-1 gap-[var(--db-gap)] lg:grid-cols-2">
        <DbCard>
          <h2 className="db-heading flex items-center gap-2 text-sm font-semibold">
            <KeyRound className="h-4 w-4 text-[var(--db-accent)]" />
            Change 4-Digit App PIN
          </h2>
          <p className="mt-1 text-xs text-[var(--db-fg-muted)]">
            Default dev PIN is <code>1234</code>. Stored locally with DPAPI + PBKDF2-SHA256.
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
            <Server className="h-4 w-4 text-[var(--db-accent)]" />
            Local Update Server (No GitHub)
          </h2>
          <div className="divide-y divide-[var(--db-border)] text-xs">
            <div className="flex justify-between py-2">
              <span className="text-[var(--db-fg-muted)]">Windows Engine Version</span>
              <span className="font-mono">{status.engineVersion} (.NET 10 Native AOT)</span>
            </div>
            <div className="flex justify-between py-2">
              <span className="text-[var(--db-fg-muted)]">UI Bundle Version</span>
              <span className="font-mono">{status.uiVersion} (Frost Glass only)</span>
            </div>
            <div className="flex justify-between py-2">
              <span className="text-[var(--db-fg-muted)]">IPC Transport</span>
              <DbBadge tone="ok">{status.mode === 'live-ipc' ? 'Named Pipe ACL' : 'Browser Simulator'}</DbBadge>
            </div>
            <div className="flex justify-between py-2">
              <span className="text-[var(--db-fg-muted)]">Local Storage</span>
              <DbBadge tone="accent">%ProgramData%\DeadBolt</DbBadge>
            </div>
          </div>

          <label className="block text-xs text-[var(--db-fg-muted)]">
            Local Server URL
            <div className="mt-1 flex gap-2">
              <input
                type="url"
                value={serverUrl}
                onChange={(e) => setServerUrl(e.target.value)}
                placeholder="http://127.0.0.1:8787"
                className="flex-1 border border-[var(--db-border)] bg-[var(--db-surface-muted)] px-3 py-1.5 font-mono text-xs text-[var(--db-fg)] rounded-[var(--db-radius-sm)] focus:border-[var(--db-accent)] focus:outline-none"
              />
              <DbButton type="button" variant="outline" size="sm" onClick={handleSaveServerUrl}>
                Save
              </DbButton>
            </div>
          </label>

          <div className="flex flex-wrap gap-2 pt-1">
            <DbButton type="button" variant="primary" onClick={handleCheckOta} disabled={otaBusy}>
              <RefreshCw className="h-3.5 w-3.5" /> {otaBusy ? 'Checking…' : 'Check Local Updates'}
            </DbButton>
            {otaResult?.uiUpdateAvailable && isWebViewHost() && (
              <DbButton type="button" variant="outline" onClick={handleApplyUiPatch} disabled={otaBusy}>
                <DownloadCloud className="h-3.5 w-3.5" /> Install UI Patch v{otaResult.latestUiVersion}
              </DbButton>
            )}
            {otaResult?.msiUpdateAvailable && isWebViewHost() && (
              <DbButton type="button" variant="outline" onClick={handleApplyMsiUpdate} disabled={otaBusy}>
                <PackageCheck className="h-3.5 w-3.5" /> Install MSI v{otaResult.latestMsiVersion}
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

      <DbCard className="space-y-3">
        <h2 className="db-heading flex items-center gap-2 text-sm font-semibold">
          <LayoutGrid className="h-4 w-4 text-[var(--db-accent)]" />
          Frost Glass Layout Preferences
        </h2>
        <div className="flex flex-wrap items-center gap-4 text-xs">
          <div className="flex items-center gap-2">
            <span className="text-[var(--db-fg-muted)]">Navigation:</span>
            <DbButton size="sm" variant={prefs.navLayout === 'sidebar' ? 'primary' : 'outline'} onClick={() => updatePrefs({ navLayout: 'sidebar' })}>
              Left Sidebar
            </DbButton>
            <DbButton size="sm" variant={prefs.navLayout === 'dock' ? 'primary' : 'outline'} onClick={() => updatePrefs({ navLayout: 'dock' })}>
              Bottom Dock
            </DbButton>
          </div>
          <div className="flex items-center gap-2">
            <span className="text-[var(--db-fg-muted)]">Density:</span>
            {(['compact', 'comfortable', 'spacious'] as CardDensity[]).map((d) => (
              <DbButton key={d} size="sm" variant={prefs.density === d ? 'primary' : 'outline'} onClick={() => updatePrefs({ density: d })}>
                {d[0].toUpperCase() + d.slice(1)}
              </DbButton>
            ))}
          </div>
        </div>
      </DbCard>
    </DbMotionPanel>
  );
}

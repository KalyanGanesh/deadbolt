import { useEffect, useState } from 'react';
import QRCode from 'qrcode';
import { Bluetooth, Check, Cloud, KeyRound, LogOut, QrCode, RefreshCw, ShieldAlert, ShieldCheck, Smartphone } from 'lucide-react';
import { DbBadge, DbButton, DbCard, DbMotionPanel } from '@/components/ui/primitives';
import { callHostIpc, isWebViewHost, type SupabaseStatus } from '@/lib/ipcClient';
import type { ServiceStatus } from '@/lib/types';

interface PairingQrPayload {
  version: number;
  sessionId: string;
  pcDeviceId: string;
  pcDisplayName: string;
  pcEd25519PublicKey: string;
  pcEcdhPublicKey: string;
  bleMac: string | null;
  bleServiceUuid: string;
  nonce: string;
  issuedAt: string;
  expiresAt: string;
}

export function PairingPage({ status }: { status: ServiceStatus }) {
  const [url, setUrl] = useState('https://ozzxbjpfjyukuxjmevsl.supabase.co');
  const [publishableKey, setPublishableKey] = useState('');
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [isSignUp, setIsSignUp] = useState(false);
  const [busy, setBusy] = useState(false);
  const [supaStatus, setSupaStatus] = useState<SupabaseStatus | null>(null);
  const [feedback, setFeedback] = useState<{ ok: boolean; text: string } | null>(null);
  const [qrDataUrl, setQrDataUrl] = useState<string | null>(null);
  const [qrPayload, setQrPayload] = useState<PairingQrPayload | null>(null);
  const [qrBusy, setQrBusy] = useState(false);

  useEffect(() => {
    if (!isWebViewHost()) return;
    void callHostIpc<SupabaseStatus>('supabase_get_status').then((res) => {
      if (res.ok && res.result) {
        setSupaStatus(res.result);
        if (res.result.url) setUrl(res.result.url);
        if (res.result.email) setEmail(res.result.email);
      }
    });
  }, []);

  const handleGenerateQr = async () => {
    setQrBusy(true);
    let payload: PairingQrPayload | null = null;
    if (isWebViewHost()) {
      const res = await callHostIpc<PairingQrPayload>('create_pairing_qr');
      if (res.ok && res.result) {
        payload = res.result;
      } else {
        setFeedback({ ok: false, text: res.error || 'Could not generate pairing QR.' });
        setQrBusy(false);
        return;
      }
    } else {
      const now = new Date();
      const exp = new Date(now.getTime() + 3 * 60_000);
      payload = {
        version: 1,
        sessionId: crypto.randomUUID(),
        pcDeviceId: status.deviceId,
        pcDisplayName: status.deviceName,
        pcEd25519PublicKey: 'PREVIEW_ED25519_PUBLIC_KEY_BASE64_PLACEHOLDER=',
        pcEcdhPublicKey: 'PREVIEW_ECDH_PUBLIC_KEY_BASE64_PLACEHOLDER====',
        bleMac: null,
        bleServiceUuid: '0000db01-0000-1000-8000-00805f9b34fb',
        nonce: Array.from(crypto.getRandomValues(new Uint8Array(18)), (b) => b.toString(16).padStart(2, '0')).join(''),
        issuedAt: now.toISOString(),
        expiresAt: exp.toISOString(),
      };
    }
    try {
      const dataUrl = await QRCode.toDataURL(JSON.stringify(payload), {
        width: 220,
        margin: 2,
        color: { dark: '#0B1220', light: '#FFFFFF' },
      });
      setQrPayload(payload);
      setQrDataUrl(dataUrl);
    } catch (err) {
      setFeedback({ ok: false, text: err instanceof Error ? err.message : 'QR render failed.' });
    } finally {
      setQrBusy(false);
    }
  };

  const handleAuth = async (e: React.FormEvent) => {
    e.preventDefault();
    setBusy(true);
    setFeedback(null);
    if (!isWebViewHost()) {
      setBusy(false);
      setFeedback({ ok: true, text: 'Preview mode: sign-in form validated. Run inside DeadBolt Panel to authenticate with Windows Service.' });
      return;
    }
    const res = await callHostIpc<SupabaseStatus>('supabase_sign_in', {
      url: url.trim(),
      publishableKey: publishableKey.trim(),
      email: email.trim(),
      password,
      isSignUp,
    });
    setBusy(false);
    if (res.ok && res.result) {
      setSupaStatus(res.result);
      setPassword('');
      setFeedback({ ok: true, text: isSignUp ? 'Account created. Confirm email if required.' : 'Signed in and Realtime command relay armed.' });
    } else {
      setFeedback({ ok: false, text: res.error || 'Authentication failed.' });
    }
  };

  const handleSignOut = async () => {
    const res = await callHostIpc<SupabaseStatus>('supabase_sign_out');
    if (res.ok && res.result) setSupaStatus(res.result);
    setFeedback({ ok: true, text: 'Signed out from Supabase relay.' });
  };

  const handleSyncNow = async () => {
    setBusy(true);
    const res = await callHostIpc<SupabaseStatus>('supabase_sync_now');
    setBusy(false);
    if (res.ok && res.result) {
      setSupaStatus(res.result);
      setFeedback({ ok: true, text: 'Device registration and pending command queue synced.' });
    } else {
      setFeedback({ ok: false, text: res.error || 'Sync failed.' });
    }
  };

  return (
    <DbMotionPanel className="space-y-4">
      <div>
        <h1 className="db-heading text-xl font-bold md:text-2xl">Supabase Auth &amp; QR + BLE Pairing</h1>
        <p className="mt-1 text-xs text-[var(--db-fg-muted)]">
          Connect your Windows Service to Supabase Auth + Realtime command relay and pair your Android device.
        </p>
      </div>

      <div className="grid grid-cols-1 gap-[var(--db-gap)] lg:grid-cols-2">
        <DbCard accent className="space-y-3">
          <div className="flex items-center justify-between">
            <h2 className="db-heading flex items-center gap-2 text-sm font-semibold">
              <Cloud className="h-4 w-4 text-[var(--db-accent)]" />
              Supabase Cloud Relay
            </h2>
            <DbBadge tone={supaStatus?.realtimeConnected ? 'ok' : supaStatus?.signedIn ? 'accent' : 'neutral'}>
              {supaStatus?.realtimeConnected ? 'Realtime Live' : supaStatus?.signedIn ? 'Signed In' : 'Offline'}
            </DbBadge>
          </div>

          {supaStatus?.signedIn ? (
            <div className="space-y-3 text-xs">
              <div className="divide-y divide-[var(--db-border)]">
                <div className="flex justify-between py-2">
                  <span className="text-[var(--db-fg-muted)]">Account</span>
                  <span className="font-mono">{supaStatus.email || supaStatus.userId}</span>
                </div>
                <div className="flex justify-between py-2">
                  <span className="text-[var(--db-fg-muted)]">Device ID</span>
                  <span className="font-mono break-all text-right">{supaStatus.deviceId || status.deviceId}</span>
                </div>
                <div className="flex justify-between py-2">
                  <span className="text-[var(--db-fg-muted)]">Realtime WebSocket</span>
                  <span>{supaStatus.realtimeConnected ? 'Connected' : 'Connecting…'}</span>
                </div>
              </div>
              <div className="flex flex-wrap gap-2">
                <DbButton type="button" variant="primary" onClick={handleSyncNow} disabled={busy}>
                  <RefreshCw className="h-3.5 w-3.5" /> Sync Now
                </DbButton>
                <DbButton type="button" variant="ghost" onClick={handleSignOut} disabled={busy}>
                  <LogOut className="h-3.5 w-3.5" /> Sign Out
                </DbButton>
              </div>
            </div>
          ) : (
            <form onSubmit={handleAuth} className="space-y-2.5 text-xs">
              <label className="block text-[var(--db-fg-muted)]">
                Supabase URL
                <input
                  type="url"
                  required
                  value={url}
                  onChange={(e) => setUrl(e.target.value)}
                  className="mt-1 w-full border border-[var(--db-border)] bg-[var(--db-surface-muted)] px-3 py-1.5 font-mono text-xs text-[var(--db-fg)] rounded-[var(--db-radius-sm)] focus:border-[var(--db-accent)] focus:outline-none"
                />
              </label>
              <label className="block text-[var(--db-fg-muted)]">
                Publishable Key
                <input
                  type="text"
                  required={isWebViewHost()}
                  placeholder="sb_publishable_…"
                  value={publishableKey}
                  onChange={(e) => setPublishableKey(e.target.value)}
                  className="mt-1 w-full border border-[var(--db-border)] bg-[var(--db-surface-muted)] px-3 py-1.5 font-mono text-xs text-[var(--db-fg)] rounded-[var(--db-radius-sm)] focus:border-[var(--db-accent)] focus:outline-none"
                />
              </label>
              <label className="block text-[var(--db-fg-muted)]">
                Email
                <input
                  type="email"
                  required
                  value={email}
                  onChange={(e) => setEmail(e.target.value)}
                  className="mt-1 w-full border border-[var(--db-border)] bg-[var(--db-surface-muted)] px-3 py-1.5 text-xs text-[var(--db-fg)] rounded-[var(--db-radius-sm)] focus:border-[var(--db-accent)] focus:outline-none"
                />
              </label>
              <label className="block text-[var(--db-fg-muted)]">
                Password
                <input
                  type="password"
                  required
                  minLength={6}
                  value={password}
                  onChange={(e) => setPassword(e.target.value)}
                  className="mt-1 w-full border border-[var(--db-border)] bg-[var(--db-surface-muted)] px-3 py-1.5 text-xs text-[var(--db-fg)] rounded-[var(--db-radius-sm)] focus:border-[var(--db-accent)] focus:outline-none"
                />
              </label>
              <div className="flex flex-wrap items-center gap-2 pt-1">
                <DbButton type="submit" variant="primary" disabled={busy}>
                  {busy ? 'Connecting…' : isSignUp ? 'Create Account' : 'Sign In & Connect'}
                </DbButton>
                <DbButton type="button" variant="ghost" onClick={() => setIsSignUp((v) => !v)}>
                  {isSignUp ? 'Use existing account' : 'Need an account?'}
                </DbButton>
              </div>
            </form>
          )}

          {feedback && (
            <div className="flex items-center gap-1.5 text-xs" style={{ color: feedback.ok ? 'var(--db-ok)' : 'var(--db-warn)' }}>
              {feedback.ok ? <Check className="h-3.5 w-3.5 shrink-0" /> : <ShieldAlert className="h-3.5 w-3.5 shrink-0" />}
              <span>{feedback.text}</span>
            </div>
          )}
        </DbCard>

        <DbCard className="flex flex-col items-center justify-center text-center space-y-3">
          {qrDataUrl ? (
            <img
              src={qrDataUrl}
              alt="DeadBolt Pairing QR Code"
              className="h-44 w-44 rounded-[var(--db-radius-sm)] border border-[var(--db-border-strong)] bg-white p-1"
            />
          ) : (
            <div className="flex h-44 w-44 items-center justify-center border-2 border-dashed border-[var(--db-border-strong)] bg-[var(--db-surface-muted)] rounded-[var(--db-radius-sm)]">
              <QrCode className="h-20 w-20 text-[var(--db-accent)] opacity-85" />
            </div>
          )}
          <DbBadge tone={qrPayload ? 'ok' : 'accent'}>
            {qrPayload ? `Session ${qrPayload.sessionId.slice(0, 8)}… (3m TTL)` : 'Short-Lived Pairing QR (v1)'}
          </DbBadge>
          <p className="max-w-xs text-xs text-[var(--db-fg-muted)]">
            Encodes <code>pcDeviceId</code>, Ed25519 + ECDH public keys, BLE service UUID, nonce, and 3-minute TTL matching <code>contracts/pairing-qr.schema.json</code>.
          </p>
          <DbButton type="button" variant="primary" onClick={handleGenerateQr} disabled={qrBusy}>
            <QrCode className="h-3.5 w-3.5" /> {qrBusy ? 'Generating…' : qrDataUrl ? 'Refresh QR Code' : 'Generate Live Pairing QR'}
          </DbButton>
        </DbCard>
      </div>

      <DbCard className="space-y-3">
        <h2 className="db-heading text-sm font-semibold">Pairing Flow Steps</h2>
        <ol className="grid grid-cols-1 gap-3 text-xs md:grid-cols-2">
          <li className="flex items-start gap-2.5">
            <ShieldCheck className="mt-0.5 h-4 w-4 shrink-0 text-[var(--db-accent)]" />
            <div>
              <div className="font-semibold">1. Supabase Account &amp; Email Confirmation</div>
              <div className="text-[var(--db-fg-muted)]">Register with email + password; confirm email before pairing.</div>
            </div>
          </li>
          <li className="flex items-start gap-2.5">
            <Smartphone className="mt-0.5 h-4 w-4 shrink-0 text-[var(--db-accent)]" />
            <div>
              <div className="font-semibold">2. Confirm Primary Trusted Android Device</div>
              <div className="text-[var(--db-fg-muted)]">Enforced by unique partial index on <code>public.devices</code>.</div>
            </div>
          </li>
          <li className="flex items-start gap-2.5">
            <KeyRound className="mt-0.5 h-4 w-4 shrink-0 text-[var(--db-accent)]" />
            <div>
              <div className="font-semibold">3. Encrypted Key Exchange</div>
              <div className="text-[var(--db-fg-muted)]">Android scans QR code and completes Ed25519/ECDH handshake.</div>
            </div>
          </li>
          <li className="flex items-start gap-2.5">
            <Bluetooth className="mt-0.5 h-4 w-4 shrink-0 text-[var(--db-accent)]" />
            <div>
              <div className="font-semibold">4. Offline BLE Unlock Credentials</div>
              <div className="text-[var(--db-fg-muted)]">
                PC Device ID: <code className="break-all">{supaStatus?.deviceId || status.deviceId}</code>
              </div>
            </div>
          </li>
        </ol>
      </DbCard>
    </DbMotionPanel>
  );
}

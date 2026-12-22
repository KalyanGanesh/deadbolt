import { Bluetooth, KeyRound, QrCode, ShieldCheck, Smartphone } from 'lucide-react';
import { DbBadge, DbCard, DbMotionPanel } from '@/components/ui/primitives';
import type { ServiceStatus } from '@/lib/types';

export function PairingPage({ status }: { status: ServiceStatus }) {
  return (
    <DbMotionPanel className="space-y-4">
      <div>
        <h1 className="db-heading text-xl font-bold md:text-2xl">Supabase Auth &amp; QR + BLE Pairing</h1>
        <p className="mt-1 text-xs text-[var(--db-fg-muted)]">
          Full Android QR scanner &amp; BLE offline unlock key exchange activate in Phase 2.
        </p>
      </div>

      <div className="grid grid-cols-1 gap-[var(--db-gap)] lg:grid-cols-2">
        <DbCard accent className="flex flex-col items-center justify-center text-center">
          <div className="mb-3 flex h-44 w-44 items-center justify-center border-2 border-dashed border-[var(--db-border-strong)] bg-[var(--db-surface-muted)] rounded-[var(--db-radius-sm)]">
            <QrCode className="h-24 w-24 text-[var(--db-accent)] opacity-85" />
          </div>
          <DbBadge tone="accent">Short-Lived Pairing QR (Phase 2)</DbBadge>
          <p className="mt-2 max-w-xs text-xs text-[var(--db-fg-muted)]">
            Encodes <code>pcDeviceId</code>, Ed25519 + ECDH public keys, BLE service UUID, nonce, and 3-minute TTL matching <code>contracts/pairing-qr.schema.json</code>.
          </p>
        </DbCard>

        <DbCard className="space-y-4">
          <h2 className="db-heading text-sm font-semibold">Pairing Flow Steps</h2>
          <ol className="space-y-3 text-xs">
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
                  PC Device ID: <code className="break-all">{status.deviceId}</code>
                </div>
              </div>
            </li>
          </ol>
        </DbCard>
      </div>
    </DbMotionPanel>
  );
}

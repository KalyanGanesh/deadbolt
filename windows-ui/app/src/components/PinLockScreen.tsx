import { useEffect, useRef, useState } from 'react';
import { motion } from 'motion/react';
import { Lock, Mail, ShieldCheck, Unlock } from 'lucide-react';
import { DbBadge, DbButton, DbCard } from '@/components/ui/primitives';
import { verifySimPin } from '@/lib/ipcClient';
import { useThemePrefs } from '@/lib/themeContext';
import { THEME_META, type ThemePreset } from '@/lib/types';

/**
 * Windows Control Panel 4-digit App PIN Lock Screen.
 * Desktop-first: clean keyboard PIN entry (no on-screen numeric keypad;
 * the touch numeric keypad is reserved exclusively for the Android APK).
 */
export function PinLockScreen({
  onUnlock,
  onResetEmailSent,
}: {
  onUnlock: () => void;
  onResetEmailSent: () => void;
}) {
  const { prefs, updatePrefs } = useThemePrefs();
  const [digits, setDigits] = useState('');
  const [error, setError] = useState('');
  const [cooldown, setCooldown] = useState(0);
  const [resetOpen, setResetOpen] = useState(false);
  const [resetEmail, setResetEmail] = useState('');
  const [resetSent, setResetSent] = useState(false);
  const [shakeKey, setShakeKey] = useState(0);
  const inputRef = useRef<HTMLInputElement>(null);

  useEffect(() => {
    if (!resetOpen) {
      inputRef.current?.focus();
    }
  }, [resetOpen, cooldown]);

  useEffect(() => {
    if (cooldown <= 0) return;
    const t = setInterval(() => setCooldown((c) => Math.max(0, c - 1)), 1000);
    return () => clearInterval(t);
  }, [cooldown]);

  const submitPin = (candidate: string) => {
    if (candidate.length !== 4 || cooldown > 0) return;
    const res = verifySimPin(candidate);
    if (res.valid) {
      setError('');
      setDigits('');
      onUnlock();
      return;
    }
    setShakeKey((k) => k + 1);
    setDigits('');
    if (res.retryAfterSeconds > 0) {
      setCooldown(res.retryAfterSeconds);
      setError(`Too many attempts. Cooldown: ${res.retryAfterSeconds}s`);
    } else {
      setError(`Incorrect PIN (attempt ${res.failedAttempts}/3 before cooldown)`);
    }
    inputRef.current?.focus();
  };

  const handleChange = (e: React.ChangeEvent<HTMLInputElement>) => {
    if (cooldown > 0) return;
    const cleaned = e.target.value.replace(/\D/g, '').slice(0, 4);
    setDigits(cleaned);
    setError('');
    if (cleaned.length === 4) {
      setTimeout(() => submitPin(cleaned), 100);
    }
  };

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    submitPin(digits);
  };

  const handleSendReset = (e: React.FormEvent) => {
    e.preventDefault();
    setResetSent(true);
    onResetEmailSent();
  };

  return (
    <div className="flex min-h-screen flex-col items-center justify-center p-6">
      {/* Live theme switcher on lock screen */}
      <div className="mb-6 flex flex-wrap items-center justify-center gap-2">
        {(Object.keys(THEME_META) as ThemePreset[]).map((key) => (
          <DbButton
            key={key}
            size="sm"
            variant={prefs.preset === key ? 'primary' : 'outline'}
            onClick={() => updatePrefs({ preset: key })}
          >
            {THEME_META[key].short}
          </DbButton>
        ))}
      </div>

      <motion.div
        key={shakeKey}
        initial={shakeKey > 0 ? { x: -8 } : { opacity: 0, scale: 0.98 }}
        animate={{ x: 0, opacity: 1, scale: 1 }}
        transition={{ type: 'spring', stiffness: 450, damping: 22 }}
        className="w-full max-w-sm"
      >
        <DbCard accent className="text-center">
          <div className="mx-auto mb-4 flex h-14 w-14 items-center justify-center border border-[var(--db-border-strong)] bg-[var(--db-accent-soft)] rounded-[var(--db-radius-sm)]">
            <img src="/deadbolt-mark.svg" alt="DeadBolt" className="h-9 w-9" />
          </div>

          <h1 className="db-heading text-lg font-bold text-[var(--db-fg)]">DeadBolt Panel</h1>
          <p className="mt-1 text-xs text-[var(--db-fg-muted)]">
            Type your 4-digit App PIN on your keyboard to unlock
          </p>

          <div className="mt-3 flex justify-center">
            <DbBadge tone="ok">
              <ShieldCheck className="h-3.5 w-3.5" />
              Engine Active in Background
            </DbBadge>
          </div>

          <form onSubmit={handleSubmit} className="mt-6 space-y-4">
            {/* Clean 4-box keyboard PIN input (no on-screen touch keypad on Windows) */}
            <div
              className="relative mx-auto flex w-fit cursor-text items-center justify-center gap-3"
              onClick={() => inputRef.current?.focus()}
            >
              <input
                ref={inputRef}
                type="password"
                inputMode="numeric"
                autoComplete="one-time-code"
                maxLength={4}
                disabled={cooldown > 0}
                value={digits}
                onChange={handleChange}
                aria-label="4-digit App PIN"
                className="sr-only"
              />
              {[0, 1, 2, 3].map((idx) => {
                const filled = idx < digits.length;
                const active = idx === digits.length && cooldown <= 0;
                return (
                  <div
                    key={idx}
                    className="flex h-13 w-12 items-center justify-center border-2 text-lg font-bold transition-colors rounded-[var(--db-radius-sm)]"
                    style={{
                      background: 'var(--db-surface-muted)',
                      borderColor: active || filled ? 'var(--db-accent)' : 'var(--db-border)',
                      color: 'var(--db-fg)',
                    }}
                  >
                    {filled ? '•' : ''}
                  </div>
                );
              })}
            </div>

            {error && (
              <div
                role="alert"
                className="flex items-center justify-center gap-1.5 border px-3 py-2 text-xs rounded-[var(--db-radius-sm)]"
                style={{
                  borderColor: 'color-mix(in oklab, var(--db-warn) 45%, transparent)',
                  background: 'color-mix(in oklab, var(--db-warn) 10%, transparent)',
                  color: 'var(--db-warn)',
                }}
              >
                <Lock className="h-3.5 w-3.5 shrink-0" />
                <span>{cooldown > 0 ? `Retry in ${cooldown}s` : error}</span>
              </div>
            )}

            <DbButton
              type="submit"
              variant="primary"
              className="w-full"
              disabled={digits.length !== 4 || cooldown > 0}
            >
              <Unlock className="h-4 w-4" />
              Unlock Control Panel
            </DbButton>
          </form>

          <div className="mt-5 flex flex-col gap-2 border-t border-[var(--db-border)] pt-4">
            <DbButton
              size="sm"
              variant="ghost"
              onClick={() => {
                setResetSent(false);
                setResetOpen(true);
              }}
            >
              <Mail className="h-3.5 w-3.5" />
              Forgot PIN? Reset via Supabase email
            </DbButton>
            <DbButton size="sm" variant="outline" onClick={onUnlock}>
              <Unlock className="h-3.5 w-3.5" />
              Demo Bypass (Default PIN: 1234)
            </DbButton>
          </div>
        </DbCard>
      </motion.div>

      {/* Supabase PIN reset modal */}
      {resetOpen && (
        <div
          className="fixed inset-0 z-50 flex items-center justify-center bg-black/65 p-4 backdrop-blur-sm"
          role="dialog"
          aria-modal="true"
          aria-labelledby="pin-reset-title"
        >
          <DbCard accent className="w-full max-w-sm">
            <h2 id="pin-reset-title" className="db-heading text-base font-bold">
              Reset App PIN via Supabase
            </h2>
            <p className="mt-1.5 text-xs text-[var(--db-fg-muted)]">
              A signed reset link (`deadbolt://pin-reset`) will be dispatched to your verified account email.
            </p>
            {resetSent ? (
              <div className="mt-4 space-y-3">
                <DbBadge tone="ok" className="w-full justify-center py-2">
                  <ShieldCheck className="h-4 w-4" />
                  Reset email queued (simulated in Phase 1)
                </DbBadge>
                <DbButton variant="primary" className="w-full" onClick={() => setResetOpen(false)}>
                  Return to PIN Lock
                </DbButton>
              </div>
            ) : (
              <form onSubmit={handleSendReset} className="mt-4 space-y-3">
                <label className="block text-xs text-[var(--db-fg-muted)]">
                  Account Email
                  <input
                    type="email"
                    required
                    value={resetEmail}
                    onChange={(e) => setResetEmail(e.target.value)}
                    placeholder="you@example.com"
                    className="mt-1 w-full border border-[var(--db-border)] bg-[var(--db-surface-muted)] px-3 py-2 text-sm text-[var(--db-fg)] rounded-[var(--db-radius-sm)] focus:border-[var(--db-accent)] focus:outline-none"
                  />
                </label>
                <div className="flex justify-end gap-2">
                  <DbButton type="button" variant="ghost" onClick={() => setResetOpen(false)}>
                    Cancel
                  </DbButton>
                  <DbButton type="submit" variant="primary">
                    Send Reset Link
                  </DbButton>
                </div>
              </form>
            )}
          </DbCard>
        </div>
      )}
    </div>
  );
}

import React from 'react';
import { motion } from 'motion/react';
import {
  Activity,
  Blocks,
  Lock,
  Palette,
  QrCode,
  ScrollText,
  Settings,
  ShieldCheck,
  Sparkles,
} from 'lucide-react';
import { DbBadge, DbButton } from '@/components/ui/primitives';
import { useThemePrefs } from '@/lib/themeContext';
import { THEME_META, type AppPage, type ServiceStatus, type ThemePreset } from '@/lib/types';
import { cn, formatUptime } from '@/lib/utils';

const NAV_ITEMS: Array<{ id: AppPage; label: string; short: string; icon: React.ComponentType<{ className?: string }> }> = [
  { id: 'overview', label: 'Overview', short: 'Home', icon: Activity },
  { id: 'studio', label: 'Theme Studio', short: 'Themes', icon: Palette },
  { id: 'modules', label: 'Modules', short: 'Modules', icon: Blocks },
  { id: 'audit', label: 'Audit Log', short: 'Audit', icon: ScrollText },
  { id: 'pairing', label: 'Pairing & Auth', short: 'Pairing', icon: QrCode },
  { id: 'settings', label: 'Settings', short: 'Settings', icon: Settings },
];

export function AppShell({
  page,
  onNavigate,
  status,
  onLock,
  children,
}: {
  page: AppPage;
  onNavigate: (p: AppPage) => void;
  status: ServiceStatus;
  onLock: () => void;
  children: React.ReactNode;
}) {
  const { prefs, updatePrefs, motionDuration } = useThemePrefs();
  const isDock = prefs.navLayout === 'dock';
  const isMaglev = prefs.preset === 'maglev';

  return (
    <div className="flex min-h-screen w-full flex-col">
      {/* Compact top status strip — extra crisp in Maglev Clean */}
      <header
        className={cn(
          'sticky top-0 z-30 flex flex-wrap items-center justify-between gap-2 border-b border-[var(--db-border)] px-4 backdrop-blur-md',
          isMaglev ? 'h-11 bg-[var(--db-surface)]' : 'min-h-14 py-2 bg-[var(--db-surface)]',
        )}
      >
        <div className="flex items-center gap-3">
          <div className="flex h-8 w-8 items-center justify-center border border-[var(--db-border-strong)] bg-[var(--db-accent-soft)] rounded-[var(--db-radius-sm)]">
            <img src="/deadbolt-mark.svg" alt="DeadBolt" className="h-5 w-5" />
          </div>
          <div className="leading-tight">
            <div className="db-heading flex items-center gap-2 text-sm font-bold">
              <span>DeadBolt</span>
              {prefs.preset === 'ascii' && (
                <span className="text-[11px] font-normal text-[var(--db-accent)]">[v{status.engineVersion}]</span>
              )}
            </div>
            {!isMaglev && (
              <div className="text-[11px] text-[var(--db-fg-muted)]">
                {status.deviceName} · {status.mode === 'live-ipc' ? 'Named Pipe IPC' : 'Browser Preview Simulator'}
              </div>
            )}
          </div>
        </div>

        {/* Quick live status badges */}
        <div className="flex flex-wrap items-center gap-2">
          <DbBadge tone="ok">
            <span className="db-pulse-dot inline-block h-1.5 w-1.5 rounded-full bg-[var(--db-ok)]" />
            Service: {status.serviceState}
          </DbBadge>
          <DbBadge tone="accent" className="hidden sm:inline-flex">
            <ShieldCheck className="h-3.5 w-3.5" />
            Watchdog: {status.watchdogState}
          </DbBadge>
          <span className="hidden text-[11px] text-[var(--db-fg-muted)] tabular-nums md:inline">
            Up {formatUptime(status.uptimeSeconds)}
          </span>
        </div>

        {/* Quick live theme pills + Lock */}
        <div className="flex items-center gap-1.5">
          <div className="hidden items-center gap-1 border border-[var(--db-border)] bg-[var(--db-surface-muted)] p-0.5 rounded-[var(--db-radius-sm)] xl:flex">
            {(Object.keys(THEME_META) as ThemePreset[]).map((key) => (
              <button
                key={key}
                type="button"
                onClick={() => updatePrefs({ preset: key })}
                className={cn(
                  'cursor-pointer px-2 py-1 text-[11px] font-medium transition-colors rounded-[calc(var(--db-radius-sm)*0.8)]',
                  prefs.preset === key
                    ? 'bg-[var(--db-accent)] text-[var(--db-accent-fg)]'
                    : 'text-[var(--db-fg-muted)] hover:text-[var(--db-fg)]',
                )}
              >
                {THEME_META[key].short}
              </button>
            ))}
          </div>
          <DbButton
            size="sm"
            variant="outline"
            onClick={() => updatePrefs({ navLayout: isDock ? 'sidebar' : 'dock' })}
            title="Toggle Sidebar / Bottom Dock"
          >
            <Sparkles className="h-3.5 w-3.5" />
            <span className="hidden sm:inline">{isDock ? 'Dock' : 'Sidebar'}</span>
          </DbButton>
          <DbButton size="sm" variant="default" onClick={onLock} title="Lock Control Panel (PIN)">
            <Lock className="h-3.5 w-3.5" />
            <span className="hidden sm:inline">Lock</span>
          </DbButton>
        </div>
      </header>

      <div className="flex flex-1">
        {/* Left Sidebar Layout */}
        {!isDock && (
          <aside className="hidden w-56 shrink-0 flex-col border-r border-[var(--db-border)] bg-[var(--db-surface)] p-3 md:flex">
            <nav className="flex flex-1 flex-col gap-1" aria-label="Main navigation">
              {NAV_ITEMS.map((item) => {
                const Icon = item.icon;
                const active = page === item.id;
                return (
                  <button
                    key={item.id}
                    type="button"
                    onClick={() => onNavigate(item.id)}
                    aria-current={active ? 'page' : undefined}
                    className={cn(
                      'relative flex cursor-pointer items-center gap-2.5 px-3 py-2 text-left text-sm font-medium transition-colors rounded-[var(--db-radius-sm)]',
                      active
                        ? 'text-[var(--db-accent-fg)]'
                        : 'text-[var(--db-fg-muted)] hover:bg-[var(--db-surface-muted)] hover:text-[var(--db-fg)]',
                    )}
                  >
                    {active && (
                      <motion.span
                        layoutId="db-nav-pill"
                        transition={{ type: 'spring', stiffness: 460, damping: 32, duration: motionDuration(0.3) }}
                        className="absolute inset-0 rounded-[var(--db-radius-sm)] bg-[var(--db-accent)]"
                      />
                    )}
                    <Icon className="relative z-10 h-4 w-4 shrink-0" />
                    <span className="relative z-10 truncate">{item.label}</span>
                  </button>
                );
              })}
            </nav>

            <div className="mt-4 border-t border-[var(--db-border)] pt-3 text-[11px] text-[var(--db-fg-muted)]">
              <div className="flex items-center justify-between">
                <span>Active Modules</span>
                <span className="font-mono font-semibold text-[var(--db-fg)] tabular-nums">{status.activeModules}</span>
              </div>
              <div className="mt-1 flex items-center justify-between">
                <span>Theme</span>
                <span className="text-[var(--db-accent)]">{THEME_META[prefs.preset].short}</span>
              </div>
              <div className="mt-1 flex items-center justify-between">
                <span>UI Bundle</span>
                <span className="font-mono">v{status.uiVersion}</span>
              </div>
            </div>
          </aside>
        )}

        {/* Main Content Area */}
        <main
          className={cn(
            'flex-1 overflow-x-hidden p-4 md:p-6',
            isDock ? 'pb-24' : 'pb-20 md:pb-6',
          )}
        >
          <div className="mx-auto w-full max-w-7xl">{children}</div>
        </main>
      </div>

      {/* Bottom Dock Layout (always shown when dock selected, and on mobile viewports) */}
      <nav
        aria-label="Dock navigation"
        className={cn(
          'fixed bottom-3 left-1/2 z-40 flex -translate-x-1/2 items-center gap-1 border border-[var(--db-border-strong)] bg-[var(--db-surface-elevated)] p-1.5 backdrop-blur-xl rounded-[var(--db-radius)]',
          !isDock && 'md:hidden',
        )}
        style={{ boxShadow: 'var(--db-card-shadow)' }}
      >
        {NAV_ITEMS.map((item) => {
          const Icon = item.icon;
          const active = page === item.id;
          return (
            <button
              key={item.id}
              type="button"
              onClick={() => onNavigate(item.id)}
              aria-current={active ? 'page' : undefined}
              className={cn(
                'relative flex cursor-pointer items-center gap-1.5 px-3 py-2 text-xs font-medium transition-colors rounded-[var(--db-radius-sm)]',
                active
                  ? 'bg-[var(--db-accent)] text-[var(--db-accent-fg)]'
                  : 'text-[var(--db-fg-muted)] hover:bg-[var(--db-surface-muted)] hover:text-[var(--db-fg)]',
              )}
            >
              <Icon className="h-4 w-4 shrink-0" />
              <span className="hidden sm:inline">{item.short}</span>
            </button>
          );
        })}
      </nav>
    </div>
  );
}

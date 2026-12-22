import { Check, Gauge, LayoutPanelLeft, MonitorSmartphone, Palette, RotateCcw, ShieldCheck, Type } from 'lucide-react';
import { CpuRamChart, NetworkBarChart } from '@/components/charts/TelemetryCharts';
import { DbBadge, DbButton, DbCard, DbMotionPanel, DbSwitch } from '@/components/ui/primitives';
import { useThemePrefs } from '@/lib/themeContext';
import {
  THEME_META,
  type AnimationSpeed,
  type AuditEvent,
  type CardDensity,
  type TelemetryPoint,
  type ThemePreset,
} from '@/lib/types';

export function ThemeStudioPage({
  telemetry,
  logs,
}: {
  telemetry: TelemetryPoint[];
  logs: AuditEvent[];
}) {
  const { prefs, updatePrefs, resetPrefs } = useThemePrefs();
  const presets: ThemePreset[] = ['frost', 'retro', 'ascii', 'maglev'];
  const speeds: Array<{ label: string; value: AnimationSpeed }> = [
    { label: '0× Instant', value: 0 },
    { label: '0.6× Snappy', value: 0.6 },
    { label: '1× Normal', value: 1 },
    { label: '1.5× Relaxed', value: 1.5 },
  ];
  const densities: CardDensity[] = ['compact', 'comfortable', 'spacious'];

  return (
    <DbMotionPanel className="space-y-5">
      <div className="flex flex-wrap items-end justify-between gap-3">
        <div>
          <h1 className="db-heading flex items-center gap-2 text-xl font-bold md:text-2xl">
            <Palette className="h-5 w-5 text-[var(--db-accent)]" />
            Live Theme &amp; Layout Studio
          </h1>
          <p className="mt-1 text-xs text-[var(--db-fg-muted)]">
            Review Gate 1 — Compare all 4 live themes with real interactive charts, zero red glow, and instant layout controls.
          </p>
        </div>
        <DbButton size="sm" variant="outline" onClick={resetPrefs}>
          <RotateCcw className="h-3.5 w-3.5" /> Reset Defaults
        </DbButton>
      </div>

      {/* Live Customization Controls */}
      <DbCard accent>
        <div className="grid grid-cols-1 gap-4 md:grid-cols-2 lg:grid-cols-4">
          {/* Navigation layout */}
          <div>
            <div className="mb-2 flex items-center gap-1.5 text-xs font-semibold text-[var(--db-fg-muted)]">
              <LayoutPanelLeft className="h-3.5 w-3.5" /> Navigation Layout
            </div>
            <div className="flex gap-1.5">
              <DbButton
                size="sm"
                className="flex-1"
                variant={prefs.navLayout === 'sidebar' ? 'primary' : 'outline'}
                onClick={() => updatePrefs({ navLayout: 'sidebar' })}
              >
                Left Sidebar
              </DbButton>
              <DbButton
                size="sm"
                className="flex-1"
                variant={prefs.navLayout === 'dock' ? 'primary' : 'outline'}
                onClick={() => updatePrefs({ navLayout: 'dock' })}
              >
                Bottom Dock
              </DbButton>
            </div>
          </div>

          {/* Density */}
          <div>
            <div className="mb-2 flex items-center gap-1.5 text-xs font-semibold text-[var(--db-fg-muted)]">
              <MonitorSmartphone className="h-3.5 w-3.5" /> Card Density
            </div>
            <div className="flex flex-wrap gap-1.5">
              {densities.map((d) => (
                <DbButton
                  key={d}
                  size="sm"
                  className="flex-1 capitalize"
                  variant={prefs.density === d ? 'primary' : 'outline'}
                  onClick={() => updatePrefs({ density: d })}
                >
                  {d === 'comfortable' ? 'Comfy' : d}
                </DbButton>
              ))}
            </div>
          </div>

          {/* Animation speed */}
          <div>
            <div className="mb-2 flex items-center gap-1.5 text-xs font-semibold text-[var(--db-fg-muted)]">
              <Gauge className="h-3.5 w-3.5" /> Animation Speed
            </div>
            <div className="grid grid-cols-2 gap-1.5">
              {speeds.map((s) => (
                <DbButton
                  key={s.value}
                  size="sm"
                  variant={prefs.animationSpeed === s.value ? 'primary' : 'outline'}
                  onClick={() => updatePrefs({ animationSpeed: s.value })}
                >
                  {s.label}
                </DbButton>
              ))}
            </div>
          </div>

          {/* Font pairing & ASCII palette */}
          <div className="space-y-2">
            <div>
              <div className="mb-2 flex items-center gap-1.5 text-xs font-semibold text-[var(--db-fg-muted)]">
                <Type className="h-3.5 w-3.5" /> Font Pairing
              </div>
              <div className="flex gap-1.5">
                <DbButton
                  size="sm"
                  className="flex-1"
                  variant={prefs.fontPairing === 'default' ? 'primary' : 'outline'}
                  onClick={() => updatePrefs({ fontPairing: 'default' })}
                >
                  Primary
                </DbButton>
                <DbButton
                  size="sm"
                  className="flex-1"
                  variant={prefs.fontPairing === 'alt' ? 'primary' : 'outline'}
                  onClick={() => updatePrefs({ fontPairing: 'alt' })}
                >
                  Alternate
                </DbButton>
              </div>
            </div>
            <div className="flex items-center justify-between pt-0.5 text-[11px] text-[var(--db-fg-muted)]">
              <span>ASCII Palette:</span>
              <div className="flex gap-1">
                <DbButton
                  size="sm"
                  variant={prefs.asciiPalette === 'phosphor' ? 'primary' : 'ghost'}
                  onClick={() => updatePrefs({ asciiPalette: 'phosphor' })}
                >
                  Green
                </DbButton>
                <DbButton
                  size="sm"
                  variant={prefs.asciiPalette === 'amber' ? 'primary' : 'ghost'}
                  onClick={() => updatePrefs({ asciiPalette: 'amber' })}
                >
                  Amber
                </DbButton>
              </div>
            </div>
          </div>
        </div>
      </DbCard>

      {/* 4-Way Live Theme Comparison Grid */}
      <div className="grid grid-cols-1 gap-5 lg:grid-cols-2">
        {presets.map((preset) => {
          const meta = THEME_META[preset];
          const isActive = prefs.preset === preset;

          return (
            <section
              key={preset}
              data-theme={preset}
              data-ascii={prefs.asciiPalette}
              data-font={prefs.fontPairing}
              data-density={prefs.density}
              className="overflow-hidden border p-4 transition-all"
              style={{
                background: 'var(--db-bg-gradient)',
                borderColor: isActive ? 'var(--db-accent)' : 'var(--db-border)',
                borderWidth: isActive ? 2 : 1,
                borderRadius: 'var(--db-radius)',
                color: 'var(--db-fg)',
                fontFamily: 'var(--db-font-body)',
              }}
            >
              {/* Theme Header */}
              <div className="mb-3 flex flex-wrap items-start justify-between gap-2">
                <div>
                  <div className="flex items-center gap-2">
                    <h2 className="db-heading text-sm font-bold">{meta.label}</h2>
                    {isActive && (
                      <DbBadge tone="accent">
                        <Check className="h-3 w-3" /> Active
                      </DbBadge>
                    )}
                  </div>
                  <p className="mt-1 text-[11px] text-[var(--db-fg-muted)]">{meta.tagline}</p>
                  <div className="mt-1.5 flex items-center gap-1.5">
                    {meta.swatch.map((hex) => (
                      <span
                        key={hex}
                        title={hex}
                        className="inline-block h-3 w-3 border border-white/25"
                        style={{ background: hex, borderRadius: preset === 'retro' || preset === 'ascii' ? '0px' : '999px' }}
                      />
                    ))}
                    <span className="ml-1 text-[10px] text-[var(--db-fg-muted)]">
                      {meta.fonts[prefs.fontPairing]}
                    </span>
                  </div>
                </div>
                <DbButton
                  size="sm"
                  variant={isActive ? 'primary' : 'outline'}
                  onClick={() => updatePrefs({ preset })}
                >
                  {isActive ? 'Selected' : 'Apply Theme'}
                </DbButton>
              </div>

              {/* Scoped Live Preview Card */}
              <div className="db-card space-y-3">
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <div className="flex items-center gap-2">
                    <ShieldCheck className="h-4 w-4 text-[var(--db-ok)]" />
                    <span className="text-xs font-semibold">Engine Armed · Watchdog OK</span>
                  </div>
                  <div className="flex items-center gap-2 text-[11px] text-[var(--db-fg-muted)]">
                    <span>Screenshots</span>
                    <DbSwitch checked={true} onCheckedChange={() => updatePrefs({ preset })} ariaLabel={`Preview switch ${preset}`} />
                  </div>
                </div>

                {/* Real Interactive Recharts inside each theme */}
                <div className="grid grid-cols-1 gap-2 sm:grid-cols-2">
                  <div>
                    <div className="mb-1 text-[10px] uppercase tracking-wider text-[var(--db-fg-muted)]">
                      CPU &amp; RAM Live
                    </div>
                    <CpuRamChart data={telemetry.slice(-12)} height={125} preset={preset} compact />
                  </div>
                  <div>
                    <div className="mb-1 text-[10px] uppercase tracking-wider text-[var(--db-fg-muted)]">
                      Net RX/TX KB/s
                    </div>
                    <NetworkBarChart data={telemetry.slice(-10)} height={125} preset={preset} compact />
                  </div>
                </div>

                {/* Mini audit table rows */}
                <div className="border-t border-[var(--db-border)] pt-2">
                  <div className="mb-1 text-[10px] uppercase tracking-wider text-[var(--db-fg-muted)]">
                    Sample Audit Ledger
                  </div>
                  <div className="space-y-1 text-[11px]">
                    {logs.slice(0, 3).map((l) => (
                      <div key={l.eventId} className="flex items-center justify-between gap-2">
                        <span className="truncate font-mono">
                          #{l.seq} {l.moduleId} · {l.action}
                        </span>
                        <DbBadge tone={l.result === 'ok' ? 'ok' : 'warn'}>{l.result}</DbBadge>
                      </div>
                    ))}
                  </div>
                </div>
              </div>
            </section>
          );
        })}
      </div>
    </DbMotionPanel>
  );
}

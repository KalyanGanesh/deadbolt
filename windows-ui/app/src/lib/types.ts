export type ThemePreset = 'frost' | 'retro' | 'ascii' | 'maglev';
export type NavLayout = 'sidebar' | 'dock';
export type CardDensity = 'compact' | 'comfortable' | 'spacious';
export type AnimationSpeed = 0 | 0.6 | 1 | 1.5;
export type FontPairing = 'default' | 'alt';
export type AsciiPalette = 'phosphor' | 'amber';

export interface ThemePrefs {
  preset: ThemePreset;
  navLayout: NavLayout;
  density: CardDensity;
  animationSpeed: AnimationSpeed;
  fontPairing: FontPairing;
  asciiPalette: AsciiPalette;
}

export interface ModuleState {
  id: string;
  name: string;
  description: string;
  category: 'foundation' | 'core' | 'extra_security' | 'rich_extras' | 'emergency' | 'deferred';
  riskLevel: 'low' | 'medium' | 'high' | 'critical';
  requiresBiometric: boolean;
  userToggleable: boolean;
  enabled: boolean;
  alwaysActive: boolean;
  hasSafetyTimer: boolean;
  phase: number | null;
  status: 'active' | 'planned' | 'deferred';
  health: string;
  actions: string[];
}

export interface AuditEvent {
  eventId: string;
  seq: number;
  timestamp: string;
  actor: string;
  source: 'service' | 'watchdog' | 'cli' | 'windows_ui' | 'android' | 'ble_offline' | 'system';
  moduleId: string;
  action: string;
  result: 'ok' | 'denied' | 'failed' | 'warning';
  prevHash: string;
  eventHash: string;
}

export interface TelemetryPoint {
  time: string;
  cpu: number;
  ram: number;
  rx: number;
  tx: number;
}

export interface ServiceStatus {
  serviceState: 'running' | 'stopped';
  watchdogState: 'healthy' | 'standby';
  tamperProtection: boolean;
  engineVersion: string;
  uiVersion: string;
  deviceName: string;
  deviceId: string;
  ipcConnected: boolean;
  mode: 'live-ipc' | 'browser-simulator';
  supabasePaired: boolean;
  pinConfigured: boolean;
  pinLocked: boolean;
  activeModules: number;
  uptimeSeconds: number;
}

export interface PinVerifyResult {
  valid: boolean;
  failedAttempts: number;
  retryAfterSeconds: number;
}

export type AppPage = 'overview' | 'studio' | 'modules' | 'audit' | 'pairing' | 'settings';

export const THEME_META: Record<
  ThemePreset,
  {
    label: string;
    short: string;
    tagline: string;
    fonts: { default: string; alt: string };
    swatch: string[];
  }
> = {
  frost: {
    label: 'Frost Glass',
    short: 'Frost',
    tagline: 'Frosted glass, ultra-fluid spring panels, rounded cards, clean typography.',
    fonts: { default: 'Plus Jakarta Sans + Inter', alt: 'Inter + Plus Jakarta Sans' },
    swatch: ['#0B1220', '#38BDF8', '#818CF8', '#34D399'],
  },
  retro: {
    label: 'Retro / Pixelated',
    short: 'Retro 8-Bit',
    tagline: 'Authentic 8-bit/16-bit aesthetic using 8bitcn pixel borders & arcade fonts.',
    fonts: { default: 'Press Start 2P + Silkscreen', alt: 'Silkscreen + VT323' },
    swatch: ['#121A26', '#F5C542', '#4ADE80', '#38BDF8'],
  },
  ascii: {
    label: 'ASCII / Terminal',
    short: 'ASCII Term',
    tagline: 'Sharp ASCII box borders, monochrome phosphor green or amber console.',
    fonts: { default: 'JetBrains Mono', alt: 'VT323 CRT Mono' },
    swatch: ['#050C07', '#33FF77', '#FFB000', '#1E6B38'],
  },
  maglev: {
    label: 'Maglev Clean',
    short: 'Maglev',
    tagline: 'Sleek utilitarian downloader-inspired dashboard. Compact status bars, zero clutter.',
    fonts: { default: 'Inter + Tabular Mono', alt: 'Plus Jakarta + JetBrains Mono' },
    swatch: ['#09090B', '#22D3EE', '#818CF8', '#10B981'],
  },
};

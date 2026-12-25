export type ThemePreset = 'frost';
export type NavLayout = 'sidebar' | 'dock';
export type CardDensity = 'compact' | 'comfortable' | 'spacious';
export type AnimationSpeed = 0 | 0.6 | 1 | 1.5;
export type FontPairing = 'default' | 'alt';

export interface ThemePrefs {
  preset: ThemePreset;
  navLayout: NavLayout;
  density: CardDensity;
  animationSpeed: AnimationSpeed;
  fontPairing: FontPairing;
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

export type AppPage = 'overview' | 'modules' | 'audit' | 'pairing' | 'settings';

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
    short: 'Frost Glass',
    tagline: 'Frosted glass, ultra-fluid spring panels, rounded cards, clean typography.',
    fonts: { default: 'Plus Jakarta Sans + Inter', alt: 'Inter + Plus Jakarta Sans' },
    swatch: ['#0B1220', '#38BDF8', '#818CF8', '#34D399'],
  },
};

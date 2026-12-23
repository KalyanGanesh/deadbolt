import { useEffect, useState } from 'react';
import { AnimatePresence } from 'motion/react';
import { PinLockScreen } from '@/components/PinLockScreen';
import { AppShell } from '@/components/layout/AppShell';
import {
  appendAuditEntry,
  callHostIpc,
  createInitialAuditLogs,
  createInitialStatus,
  generateInitialTelemetry,
  isWebViewHost,
  loadInitialModules,
  nextTelemetryPoint,
} from '@/lib/ipcClient';
import { ThemeProvider } from '@/lib/themeContext';
import type { AppPage, AuditEvent, ModuleState, ServiceStatus, TelemetryPoint } from '@/lib/types';
import { AuditPage } from '@/pages/AuditPage';
import { ModulesPage } from '@/pages/ModulesPage';
import { OverviewPage } from '@/pages/OverviewPage';
import { PairingPage } from '@/pages/PairingPage';
import { SettingsPage } from '@/pages/SettingsPage';
import { ThemeStudioPage } from '@/pages/ThemeStudioPage';

function DeadBoltApp() {
  const [unlocked, setUnlocked] = useState(true); // Start on Live Theme Studio for Review Gate 1; Lock button tests PIN anytime
  const [page, setPage] = useState<AppPage>('studio');
  const [modules, setModules] = useState<ModuleState[]>(() => loadInitialModules());
  const [logs, setLogs] = useState<AuditEvent[]>(() => createInitialAuditLogs());
  const [telemetry, setTelemetry] = useState<TelemetryPoint[]>(() => generateInitialTelemetry(18));
  const [uptimeSeconds, setUptimeSeconds] = useState(14_820);
  const [status, setStatus] = useState<ServiceStatus>(() =>
    createInitialStatus(
      loadInitialModules().filter((m) => m.enabled).length,
      14_820,
    ),
  );

  // Live telemetry simulator (2s tick — mirrors Named Pipe telemetry_tick event)
  useEffect(() => {
    const timer = setInterval(() => {
      setTelemetry((prev) => {
        const last = prev[prev.length - 1];
        return [...prev.slice(-17), nextTelemetryPoint(last)];
      });
      setUptimeSeconds((s) => s + 2);
    }, 2000);
    return () => clearInterval(timer);
  }, []);

  useEffect(() => {
    setStatus((prev) => ({
      ...prev,
      activeModules: modules.filter((m) => m.enabled).length,
      uptimeSeconds,
      pinLocked: !unlocked,
    }));
  }, [modules, uptimeSeconds, unlocked]);

  const handleToggleModule = (id: string, enabled: boolean) => {
    if (isWebViewHost()) {
      void callHostIpc('set_module_state', { moduleId: id, enabled });
    }
    setModules((prev) =>
      prev.map((m) =>
        m.id === id && m.userToggleable && !m.alwaysActive
          ? { ...m, enabled, health: enabled ? 'healthy' : 'standby' }
          : m,
      ),
    );
    setLogs((prev) =>
      appendAuditEntry(prev, {
        actor: 'local-user',
        source: 'windows_ui',
        moduleId: id,
        action: enabled ? 'enable_module' : 'disable_module',
        result: 'ok',
      }),
    );
  };

  if (!unlocked) {
    return (
      <PinLockScreen
        onUnlock={() => {
          setUnlocked(true);
          setLogs((prev) =>
            appendAuditEntry(prev, {
              actor: 'local-user',
              source: 'windows_ui',
              moduleId: 'tamper_protection',
              action: 'pin_unlock_ok',
              result: 'ok',
            }),
          );
        }}
        onResetEmailSent={() =>
          setLogs((prev) =>
            appendAuditEntry(prev, {
              actor: 'local-user',
              source: 'windows_ui',
              moduleId: 'tamper_protection',
              action: 'pin_reset_email_requested',
              result: 'ok',
            }),
          )
        }
      />
    );
  }

  return (
    <AppShell
      page={page}
      onNavigate={setPage}
      status={status}
      onLock={() => setUnlocked(false)}
    >
      <AnimatePresence mode="wait">
        {page === 'overview' && (
          <OverviewPage
            key="overview"
            status={status}
            modules={modules}
            telemetry={telemetry}
            logs={logs}
            onNavigate={setPage}
          />
        )}
        {page === 'studio' && (
          <ThemeStudioPage key="studio" telemetry={telemetry} logs={logs} />
        )}
        {page === 'modules' && (
          <ModulesPage key="modules" modules={modules} onToggle={handleToggleModule} />
        )}
        {page === 'audit' && <AuditPage key="audit" logs={logs} />}
        {page === 'pairing' && <PairingPage key="pairing" status={status} />}
        {page === 'settings' && (
          <SettingsPage
            key="settings"
            status={status}
            onPinChanged={() =>
              setLogs((prev) =>
                appendAuditEntry(prev, {
                  actor: 'local-user',
                  source: 'windows_ui',
                  moduleId: 'tamper_protection',
                  action: 'pin_changed',
                  result: 'ok',
                }),
              )
            }
          />
        )}
      </AnimatePresence>
    </AppShell>
  );
}

export default function App() {
  return (
    <ThemeProvider>
      <DeadBoltApp />
    </ThemeProvider>
  );
}

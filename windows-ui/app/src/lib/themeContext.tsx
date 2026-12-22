import React, { createContext, useContext, useEffect, useState } from 'react';
import type { ThemePrefs } from './types';

const STORAGE_KEY = 'deadbolt.themePrefs.v1';

const DEFAULT_PREFS: ThemePrefs = {
  preset: 'frost',
  navLayout: 'sidebar',
  density: 'comfortable',
  animationSpeed: 1,
  fontPairing: 'default',
  asciiPalette: 'phosphor',
};

interface ThemeContextValue {
  prefs: ThemePrefs;
  updatePrefs: (patch: Partial<ThemePrefs>) => void;
  resetPrefs: () => void;
  motionDuration: (baseSeconds: number) => number;
}

const ThemeContext = createContext<ThemeContextValue | null>(null);

export function ThemeProvider({ children }: { children: React.ReactNode }) {
  const [prefs, setPrefs] = useState<ThemePrefs>(() => {
    try {
      const saved = localStorage.getItem(STORAGE_KEY);
      if (saved) {
        const parsed = JSON.parse(saved) as Omit<Partial<ThemePrefs>, 'preset'> & { preset?: string };
        // Migrate legacy preset key seamlessly
        const migratedPreset = parsed.preset === 'telegram' ? 'frost' : parsed.preset;
        return {
          ...DEFAULT_PREFS,
          ...parsed,
          preset: (migratedPreset as ThemePrefs['preset']) || DEFAULT_PREFS.preset,
        };
      }
    } catch {
      // Ignore storage errors
    }
    return DEFAULT_PREFS;
  });

  useEffect(() => {
    const root = document.documentElement;
    root.setAttribute('data-theme', prefs.preset);
    root.setAttribute('data-density', prefs.density);
    root.setAttribute('data-font', prefs.fontPairing);
    root.setAttribute('data-ascii', prefs.asciiPalette);
    root.style.setProperty('--db-anim-scale', String(prefs.animationSpeed));
    try {
      localStorage.setItem(STORAGE_KEY, JSON.stringify(prefs));
    } catch {
      // Ignore quota errors
    }
  }, [prefs]);

  const updatePrefs = (patch: Partial<ThemePrefs>) =>
    setPrefs((prev) => ({ ...prev, ...patch }));

  const resetPrefs = () => setPrefs(DEFAULT_PREFS);

  const motionDuration = (baseSeconds: number) =>
    prefs.animationSpeed === 0 ? 0 : baseSeconds * prefs.animationSpeed;

  return (
    <ThemeContext.Provider value={{ prefs, updatePrefs, resetPrefs, motionDuration }}>
      {children}
    </ThemeContext.Provider>
  );
}

export function useThemePrefs(): ThemeContextValue {
  const ctx = useContext(ThemeContext);
  if (!ctx) throw new Error('useThemePrefs must be used within ThemeProvider');
  return ctx;
}

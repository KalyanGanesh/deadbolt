import React, { createContext, useContext, useEffect, useState } from 'react';
import type { ThemePrefs } from './types';

const STORAGE_KEY = 'deadbolt.themePrefs.v2';

const DEFAULT_PREFS: ThemePrefs = {
  preset: 'frost',
  navLayout: 'sidebar',
  density: 'comfortable',
  animationSpeed: 1,
  fontPairing: 'default',
};

interface ThemeContextValue {
  prefs: ThemePrefs;
  updatePrefs: (patch: Partial<Omit<ThemePrefs, 'preset'>>) => void;
  resetPrefs: () => void;
  motionDuration: (baseSeconds: number) => number;
}

const ThemeContext = createContext<ThemeContextValue | null>(null);

export function ThemeProvider({ children }: { children: React.ReactNode }) {
  const [prefs, setPrefs] = useState<ThemePrefs>(() => {
    try {
      const saved = localStorage.getItem(STORAGE_KEY);
      if (saved) {
        const parsed = JSON.parse(saved) as Partial<ThemePrefs>;
        return {
          ...DEFAULT_PREFS,
          ...parsed,
          preset: 'frost', // Always locked to Frost Glass
        };
      }
    } catch {
      // Ignore storage errors
    }
    return DEFAULT_PREFS;
  });

  useEffect(() => {
    const root = document.documentElement;
    root.setAttribute('data-theme', 'frost');
    root.setAttribute('data-density', prefs.density);
    root.setAttribute('data-font', prefs.fontPairing);
    root.removeAttribute('data-ascii');
    root.style.setProperty('--db-anim-scale', String(prefs.animationSpeed));
    try {
      localStorage.setItem(STORAGE_KEY, JSON.stringify({ ...prefs, preset: 'frost' }));
    } catch {
      // Ignore quota errors
    }
  }, [prefs]);

  const updatePrefs = (patch: Partial<Omit<ThemePrefs, 'preset'>>) =>
    setPrefs((prev) => ({ ...prev, ...patch, preset: 'frost' }));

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

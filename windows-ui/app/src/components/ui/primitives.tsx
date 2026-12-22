import React from 'react';
import * as SwitchPrimitive from '@radix-ui/react-switch';
import { motion } from 'motion/react';
import { cn } from '@/lib/utils';
import { useThemePrefs } from '@/lib/themeContext';

export function DbCard({
  className,
  children,
  accent,
  ...props
}: React.HTMLAttributes<HTMLDivElement> & { accent?: boolean }) {
  return (
    <div
      className={cn(
        'db-card transition-colors',
        accent && 'border-[var(--db-border-strong)]',
        className,
      )}
      {...props}
    >
      {children}
    </div>
  );
}

export function DbMotionPanel({
  className,
  children,
  delay = 0,
}: {
  className?: string;
  children: React.ReactNode;
  delay?: number;
}) {
  const { motionDuration } = useThemePrefs();
  const dur = motionDuration(0.28);
  return (
    <motion.div
      initial={dur === 0 ? false : { opacity: 0, y: 10 }}
      animate={{ opacity: 1, y: 0 }}
      exit={dur === 0 ? undefined : { opacity: 0, y: -6 }}
      transition={{ duration: dur, delay: dur === 0 ? 0 : delay, ease: [0.22, 1, 0.36, 1] }}
      className={className}
    >
      {children}
    </motion.div>
  );
}

export function DbButton({
  className,
  variant = 'default',
  size = 'md',
  ...props
}: React.ButtonHTMLAttributes<HTMLButtonElement> & {
  variant?: 'default' | 'primary' | 'ghost' | 'outline';
  size?: 'sm' | 'md' | 'lg';
}) {
  const base =
    'db-btn inline-flex items-center justify-center gap-2 font-medium cursor-pointer transition-all disabled:opacity-45 disabled:pointer-events-none select-none focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[var(--db-accent)]';
  const variants = {
    default: 'bg-[var(--db-surface-muted)] text-[var(--db-fg)] border border-[var(--db-border)] hover:border-[var(--db-border-strong)]',
    primary: 'bg-[var(--db-accent)] text-[var(--db-accent-fg)] border border-[var(--db-accent)] hover:brightness-110',
    outline: 'bg-transparent text-[var(--db-fg)] border border-[var(--db-border)] hover:bg-[var(--db-accent-soft)] hover:border-[var(--db-border-strong)]',
    ghost: 'bg-transparent text-[var(--db-fg-muted)] hover:text-[var(--db-fg)] hover:bg-[var(--db-surface-muted)]',
  };
  const sizes = {
    sm: 'text-xs px-2.5 py-1.5 rounded-[var(--db-radius-sm)]',
    md: 'text-sm px-3.5 py-2 rounded-[var(--db-radius-sm)]',
    lg: 'text-sm px-5 py-2.5 rounded-[var(--db-radius-sm)]',
  };
  return (
    <button
      className={cn(base, variants[variant], sizes[size], className)}
      {...props}
    />
  );
}

export function DbBadge({
  tone = 'neutral',
  className,
  children,
}: {
  tone?: 'neutral' | 'accent' | 'ok' | 'warn' | 'alert';
  className?: string;
  children: React.ReactNode;
}) {
  // Strictly NO red glow; alert tone uses calm flat border & readable text paired with icon/label.
  const styles = {
    neutral: 'bg-[var(--db-surface-muted)] text-[var(--db-fg-muted)] border-[var(--db-border)]',
    accent: 'bg-[var(--db-accent-soft)] text-[var(--db-accent)] border-[var(--db-border-strong)]',
    ok: 'bg-[color-mix(in_oklab,var(--db-ok)_14%,transparent)] text-[var(--db-ok)] border-[color-mix(in_oklab,var(--db-ok)_40%,transparent)]',
    warn: 'bg-[color-mix(in_oklab,var(--db-warn)_14%,transparent)] text-[var(--db-warn)] border-[color-mix(in_oklab,var(--db-warn)_40%,transparent)]',
    alert: 'bg-[color-mix(in_oklab,var(--db-alert)_12%,transparent)] text-[var(--db-alert)] border-[color-mix(in_oklab,var(--db-alert)_38%,transparent)]',
  };
  return (
    <span
      className={cn(
        'inline-flex items-center gap-1.5 px-2 py-0.5 text-[11px] font-medium border rounded-[var(--db-radius-sm)] whitespace-nowrap',
        styles[tone],
        className,
      )}
    >
      {children}
    </span>
  );
}

export function DbSwitch({
  checked,
  onCheckedChange,
  disabled,
  ariaLabel,
}: {
  checked: boolean;
  onCheckedChange: (checked: boolean) => void;
  disabled?: boolean;
  ariaLabel: string;
}) {
  return (
    <SwitchPrimitive.Root
      checked={checked}
      onCheckedChange={onCheckedChange}
      disabled={disabled}
      aria-label={ariaLabel}
      className={cn(
        'relative inline-flex h-6 w-11 shrink-0 cursor-pointer items-center border transition-colors',
        'rounded-[var(--db-radius-sm)] focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[var(--db-accent)]',
        'disabled:cursor-not-allowed disabled:opacity-45',
        checked
          ? 'bg-[var(--db-accent)] border-[var(--db-accent)]'
          : 'bg-[var(--db-surface-muted)] border-[var(--db-border)]',
      )}
    >
      <SwitchPrimitive.Thumb
        className={cn(
          'pointer-events-none block h-4 w-4 rounded-[calc(var(--db-radius-sm)*0.65)] transition-transform duration-150',
          checked
            ? 'translate-x-5.5 bg-[var(--db-accent-fg)]'
            : 'translate-x-1 bg-[var(--db-fg)]',
        )}
      />
    </SwitchPrimitive.Root>
  );
}

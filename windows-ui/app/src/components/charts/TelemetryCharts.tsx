import {
  Area,
  AreaChart,
  Bar,
  BarChart,
  CartesianGrid,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
} from 'recharts';
import type { TelemetryPoint, ThemePreset } from '@/lib/types';

function ChartTooltip({
  active,
  payload,
  label,
}: {
  active?: boolean;
  payload?: Array<{ name: string; value: number; color: string }>;
  label?: string;
}) {
  if (!active || !payload?.length) return null;
  return (
    <div
      className="border px-2.5 py-2 text-xs shadow-lg"
      style={{
        background: 'var(--db-surface-elevated)',
        borderColor: 'var(--db-border-strong)',
        borderRadius: 'var(--db-radius-sm)',
        color: 'var(--db-fg)',
      }}
    >
      <div className="mb-1 font-mono text-[10px] opacity-70">{label}</div>
      {payload.map((entry) => (
        <div key={entry.name} className="flex items-center justify-between gap-4 tabular-nums">
          <span className="flex items-center gap-1.5">
            <span className="inline-block h-2 w-2" style={{ background: entry.color }} />
            {entry.name}
          </span>
          <span className="font-semibold">{entry.value}</span>
        </div>
      ))}
    </div>
  );
}

export function CpuRamChart({
  data,
  height = 220,
  preset,
  compact = false,
}: {
  data: TelemetryPoint[];
  height?: number;
  preset: ThemePreset;
  compact?: boolean;
}) {
  const isStepped = preset === 'retro' || preset === 'ascii';
  return (
    <div style={{ width: '100%', height }}>
      <ResponsiveContainer>
        <AreaChart data={data} margin={{ top: 8, right: 8, left: -20, bottom: 0 }}>
          <defs>
            <linearGradient id={`db-cpu-${preset}-${compact ? 'c' : 'f'}`} x1="0" y1="0" x2="0" y2="1">
              <stop offset="5%" stopColor="var(--db-chart-1)" stopOpacity={preset === 'ascii' ? 0.25 : 0.38} />
              <stop offset="95%" stopColor="var(--db-chart-1)" stopOpacity={0.02} />
            </linearGradient>
            <linearGradient id={`db-ram-${preset}-${compact ? 'c' : 'f'}`} x1="0" y1="0" x2="0" y2="1">
              <stop offset="5%" stopColor="var(--db-chart-2)" stopOpacity={0.28} />
              <stop offset="95%" stopColor="var(--db-chart-2)" stopOpacity={0.02} />
            </linearGradient>
          </defs>
          <CartesianGrid stroke="var(--db-border)" strokeDasharray={isStepped ? '2 2' : '3 3'} vertical={false} />
          <XAxis
            dataKey="time"
            tick={{ fill: 'var(--db-fg-muted)', fontSize: compact ? 9 : 10 }}
            axisLine={false}
            tickLine={false}
            interval="preserveStartEnd"
          />
          <YAxis
            domain={[0, 100]}
            tick={{ fill: 'var(--db-fg-muted)', fontSize: compact ? 9 : 10 }}
            axisLine={false}
            tickLine={false}
            unit="%"
          />
          {!compact && <Tooltip content={<ChartTooltip />} />}
          <Area
            type={isStepped ? 'stepAfter' : 'monotone'}
            dataKey="cpu"
            name="CPU %"
            stroke="var(--db-chart-1)"
            strokeWidth={preset === 'retro' ? 2.5 : 2}
            fill={`url(#db-cpu-${preset}-${compact ? 'c' : 'f'})`}
            isAnimationActive={false}
          />
          <Area
            type={isStepped ? 'stepAfter' : 'monotone'}
            dataKey="ram"
            name="RAM %"
            stroke="var(--db-chart-2)"
            strokeWidth={preset === 'retro' ? 2.5 : 2}
            fill={`url(#db-ram-${preset}-${compact ? 'c' : 'f'})`}
            isAnimationActive={false}
          />
        </AreaChart>
      </ResponsiveContainer>
    </div>
  );
}

export function NetworkBarChart({
  data,
  height = 220,
  preset,
  compact = false,
}: {
  data: TelemetryPoint[];
  height?: number;
  preset: ThemePreset;
  compact?: boolean;
}) {
  const barRadius: [number, number, number, number] = preset === 'retro' || preset === 'ascii' ? [0, 0, 0, 0] : [4, 4, 0, 0];
  const slice = compact ? data.slice(-10) : data.slice(-14);
  return (
    <div style={{ width: '100%', height }}>
      <ResponsiveContainer>
        <BarChart data={slice} margin={{ top: 8, right: 8, left: -16, bottom: 0 }}>
          <CartesianGrid stroke="var(--db-border)" strokeDasharray="3 3" vertical={false} />
          <XAxis
            dataKey="time"
            tick={{ fill: 'var(--db-fg-muted)', fontSize: compact ? 9 : 10 }}
            axisLine={false}
            tickLine={false}
            interval="preserveStartEnd"
          />
          <YAxis
            tick={{ fill: 'var(--db-fg-muted)', fontSize: compact ? 9 : 10 }}
            axisLine={false}
            tickLine={false}
          />
          {!compact && <Tooltip content={<ChartTooltip />} />}
          <Bar dataKey="rx" name="Down KB/s" fill="var(--db-chart-3)" radius={barRadius} isAnimationActive={false} />
          <Bar dataKey="tx" name="Up KB/s" fill="var(--db-chart-4)" radius={barRadius} isAnimationActive={false} />
        </BarChart>
      </ResponsiveContainer>
    </div>
  );
}

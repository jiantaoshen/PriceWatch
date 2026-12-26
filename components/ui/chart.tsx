// Adapted from shadcn/ui (base-nova). Theme colors use the app's CSS variables.
import * as React from "react";
import * as RechartsPrimitive from "recharts";
import { cn } from "@/lib/utils";

export type ChartConfig = Record<string, { label: React.ReactNode; color: string }>;

const ChartContext = React.createContext<ChartConfig>({});
const initialDimension = { width: 320, height: 200 };

type ChartContainerProps = React.ComponentProps<"div"> & {
  config: ChartConfig;
};

export function ChartContainer({ className, children, config, style, ...props }: ChartContainerProps) {
  const colors = Object.fromEntries(
    Object.entries(config).map(([key, { color }]) => [`--color-${key}`, color]),
  );

  return (
    <ChartContext.Provider value={config}>
      <div
        data-slot="chart"
        className={cn(
          "flex aspect-video justify-center text-xs [&_.recharts-cartesian-axis-tick_text]:fill-muted-foreground [&_.recharts-cartesian-grid_line]:stroke-border [&_.recharts-curve.recharts-tooltip-cursor]:stroke-border [&_.recharts-layer]:outline-hidden",
          className,
        )}
        style={{ ...colors, ...style }}
        {...props}
      >
        <RechartsPrimitive.ResponsiveContainer initialDimension={initialDimension}>
          {children}
        </RechartsPrimitive.ResponsiveContainer>
      </div>
    </ChartContext.Provider>
  );
}

export const ChartTooltip = RechartsPrimitive.Tooltip;

type ChartTooltipContentProps = RechartsPrimitive.DefaultTooltipContentProps<
  RechartsPrimitive.TooltipValueType,
  string | number
> & { active?: boolean };

export function ChartTooltipContent({
  active, payload, label, labelFormatter, formatter,
}: ChartTooltipContentProps) {
  const config = React.useContext(ChartContext);
  if (!active || !payload?.length) return null;

  return (
    <div className="grid min-w-32 gap-1.5 rounded-lg border border-border/50 bg-background px-2.5 py-1.5 text-xs shadow-xl">
      <div className="font-medium">{labelFormatter ? labelFormatter(label, payload) : label}</div>
      {payload.map((item, index) => {
        const key = String(item.dataKey ?? item.name);
        const value = formatter
          ? formatter(item.value, item.name, item, index, payload)
          : item.value?.toLocaleString();
        return (
          <div key={key} className="flex items-center gap-2">
            <span className="size-2.5 rounded-xs" style={{ backgroundColor: config[key]?.color ?? item.color }} />
            <span className="text-muted-foreground">{config[key]?.label ?? item.name}</span>
            <span className="ml-auto font-mono font-medium tabular-nums">{value}</span>
          </div>
        );
      })}
    </div>
  );
}

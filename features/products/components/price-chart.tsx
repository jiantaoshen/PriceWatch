import { useState } from "react";
import { CartesianGrid, Line, LineChart, ReferenceDot, ReferenceLine, XAxis, YAxis } from "recharts";
import { ChartContainer, ChartTooltip, ChartTooltipContent, type ChartConfig } from "@/components/ui/chart";
import { EmptyState } from "@/components/ui/feedback";
import { MutedText, SectionTitle } from "@/components/ui/typography";
import { priceSeries } from "@/features/products/price-series";
import type { PricePoint, Product } from "@/features/products/types";
import { money, time } from "@/lib/format";

type PriceChartProps = {
  points: PricePoint[];
  currentPrice: Product["current_unit_price"];
  target: Product["target_unit_price"];
  currency: string;
};

const config = {
  price: { label: "Lowest unit price", color: "var(--color-brand)" },
  target: { label: "Target", color: "var(--color-amber-700)" },
} satisfies ChartConfig;

const dateTick = new Intl.DateTimeFormat("en-GB", { day: "numeric", month: "short" });
const yearTick = new Intl.DateTimeFormat("en-GB", { month: "short", year: "numeric" });
const timeTick = new Intl.DateTimeFormat("sv-SE", { hour: "2-digit", minute: "2-digit" });
const priceTick = new Intl.NumberFormat("sv-SE", { maximumFractionDigits: 2 });

export function PriceChart({ points, currentPrice, target, currency }: PriceChartProps) {
  const [now] = useState(Date.now);
  const { data, latest } = priceSeries(points, currentPrice, now);
  const end = data.at(-1);
  const targetPrice = target != null && Number.isFinite(Number(target)) ? Number(target) : null;
  const duration = end ? end.timestamp - data[0].timestamp : 0;
  const tickFormat = duration >= 365 * 86_400_000 ? yearTick
    : duration > 0 && duration < 86_400_000 ? timeTick : dateTick;

  return (
    <>
      <SectionTitle>Lowest Price History</SectionTitle>
      {!latest ? (
        <EmptyState>No lowest-price history yet.</EmptyState>
      ) : (
        <>
          <ChartContainer config={config} className="aspect-auto h-56 w-full sm:h-72">
            <LineChart accessibilityLayer data={data} margin={{ top: 12, right: 12, bottom: 4 }}>
              <CartesianGrid vertical={false} syncWithTicks strokeDasharray="3 5" />
              <XAxis
                dataKey="timestamp"
                type="number"
                scale="time"
                domain={["dataMin", "dataMax"]}
                ticks={duration === 0 ? [latest.timestamp] : undefined}
                tickFormatter={(timestamp: number) => timestamp > latest.timestamp ? "Today" : tickFormat.format(timestamp)}
                tickLine={false}
                axisLine={false}
                tickMargin={10}
                minTickGap={24}
              />
              <YAxis
                width="auto"
                domain={["auto", "auto"]}
                tickFormatter={priceTick.format}
                tickLine={false}
                axisLine={false}
                tickMargin={10}
                padding={{ top: 8, bottom: 8 }}
              />
              <ChartTooltip
                content={
                  <ChartTooltipContent
                    labelFormatter={(label) => Number(label) > latest.timestamp
                      ? `Last recorded: ${time(new Date(latest.timestamp))}`
                      : time(new Date(Number(label)))}
                    formatter={(value) => money(value, currency)}
                  />
                }
              />
              {targetPrice != null && (
                <ReferenceLine y={targetPrice} ifOverflow="extendDomain" stroke="var(--color-target)" strokeDasharray="6 5" />
              )}
              <Line
                dataKey="price"
                type="stepAfter"
                stroke="var(--color-price)"
                strokeWidth={2.5}
                dot={false}
                activeDot={{ r: 5 }}
                animationDuration={350}
              />
              <ReferenceDot x={latest.timestamp} y={latest.price} r={4} fill="var(--color-price)" stroke="white" />
            </LineChart>
          </ChartContainer>
          <MutedText size="xs" className="mt-2 flex flex-wrap items-center gap-x-5 gap-y-1 tabular-nums">
            <span className="inline-flex items-center gap-2">
              <span className="size-2 rounded-full bg-brand" />
              Latest best: {money(latest.price, currency)}
            </span>
            {targetPrice != null && (
              <span className="inline-flex items-center gap-2">
                <span className="w-5 border-t-2 border-dashed border-amber-700" />
                Target: {money(targetPrice, currency)}
              </span>
            )}
          </MutedText>
        </>
      )}
    </>
  );
}

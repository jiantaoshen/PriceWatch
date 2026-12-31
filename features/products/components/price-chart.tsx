import { useState } from "react";
import { CartesianGrid, Line, LineChart, ReferenceDot, ReferenceLine, ResponsiveContainer, Tooltip, XAxis, YAxis } from "recharts";
import { priceSeries } from "@/features/products/price-series";
import type { PricePoint, Product } from "@/features/products/types";
import { money, time } from "@/lib/format";

type PriceChartProps = {
  points: PricePoint[];
  currentPrice: Product["current_price"];
  target: Product["target_price"];
  currency: string;
};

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
      <h2 className="mb-4 text-lg font-semibold text-ink">Lowest Price History</h2>
      {!latest ? (
        <p className="rounded-xl border border-dashed border-line px-6 py-10 text-center text-sm text-muted-foreground">
          No lowest-price history yet.
        </p>
      ) : (
        <>
          <div className="h-56 text-xs sm:h-72">
            <ResponsiveContainer initialDimension={{ width: 320, height: 200 }}>
              <LineChart
                accessibilityLayer
                aria-label="Lowest Price History"
                data={data}
                margin={{ top: 12, right: 12, bottom: 4 }}
              >
                <CartesianGrid vertical={false} syncWithTicks stroke="var(--color-line)" strokeDasharray="3 5" />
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
                <Tooltip
                  cursor={{ stroke: "var(--color-line)" }}
                  content={({ active, payload, label }) => active && payload.length > 0 ? (
                    <div role="status" className="grid min-w-32 gap-1.5 rounded-lg border border-line/50 bg-background px-2.5 py-1.5 shadow-xl">
                      <div className="font-medium">
                        {Number(label) > latest.timestamp
                          ? `Last recorded: ${time(new Date(latest.timestamp))}`
                          : time(new Date(Number(label)))}
                      </div>
                      <div className="flex items-center gap-2">
                        <span className="size-2.5 rounded-xs bg-brand" />
                        <span className="text-muted-foreground">Lowest price</span>
                        <span className="ml-auto font-mono font-medium tabular-nums">{money(payload[0].value, currency)}</span>
                      </div>
                    </div>
                  ) : null}
                />
                {targetPrice != null && (
                  <ReferenceLine y={targetPrice} ifOverflow="extendDomain" stroke="var(--color-amber-700)" strokeDasharray="6 5" />
                )}
                <Line
                  dataKey="price"
                  type="stepAfter"
                  stroke="var(--color-brand)"
                  strokeWidth={2.5}
                  dot={false}
                  activeDot={{ r: 5 }}
                  animationDuration={350}
                />
                <ReferenceDot x={latest.timestamp} y={latest.price} r={4} fill="var(--color-brand)" stroke="white" />
              </LineChart>
            </ResponsiveContainer>
          </div>
          <p className="mt-2 flex flex-wrap items-center gap-x-5 gap-y-1 text-xs/5 text-muted-foreground tabular-nums">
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
          </p>
        </>
      )}
    </>
  );
}

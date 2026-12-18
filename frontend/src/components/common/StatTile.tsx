import type { ReactNode } from "react";
import { illustrations } from "@/assets/illustrations";

interface StatTileProps {
  label: ReactNode;
  value: ReactNode;
  illustration: "statMoney" | "statStock" | "statSeasons" | "statTasks";
  note?: ReactNode;
}

export function StatTile({ label, value, illustration, note }: StatTileProps) {
  return (
    <div className="flex min-w-0 flex-wrap items-center justify-between gap-2 rounded-xl border bg-card p-3">
      <div className="min-w-0 flex-1 basis-32">
        <div className="text-sm font-medium text-muted-foreground">{label}</div>
        <div className="mt-1 text-lg font-semibold wrap-anywhere text-primary tabular-nums">{value}</div>
      </div>
      <img src={illustrations[illustration]} alt="" className="h-14 w-16 shrink-0 object-contain" />
      {note && <div className="w-full text-xs text-muted-foreground">{note}</div>}
    </div>
  );
}

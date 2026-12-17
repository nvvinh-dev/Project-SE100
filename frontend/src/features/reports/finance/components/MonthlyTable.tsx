import { DataList } from "@/components/common/DataList";
import { MoneyText } from "@/components/common/MoneyText";
import { formatMonth } from "@/features/reports/finance/month";
import type { FinanceMonthItem } from "@/features/reports/finance/types";

export function MonthlyTable({ items }: { items: readonly FinanceMonthItem[] }) {
  return (
    <DataList
      items={items}
      getKey={(item) => item.month}
      title={(item) => formatMonth(item.month)}
      subtitle={(item) => (
        <dl>
          <div className="flex flex-wrap justify-between gap-1">
            <dt>Doanh thu</dt>
            <dd><MoneyText amount={item.revenue} /></dd>
          </div>
          <div className="flex flex-wrap justify-between gap-1">
            <dt>Chi phí</dt>
            <dd><MoneyText amount={item.cost} /></dd>
          </div>
        </dl>
      )}
      columns={[
        { header: "Tháng", cell: (item) => formatMonth(item.month) },
        { header: "Doanh thu", className: "text-right", cell: (item) => <MoneyText amount={item.revenue} /> },
        { header: "Chi phí", className: "text-right", cell: (item) => <MoneyText amount={item.cost} /> },
      ]}
    />
  );
}

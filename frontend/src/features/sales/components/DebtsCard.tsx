import { StatTile } from "@/components/common/StatTile";
import { ChevronRightIcon } from "lucide-react";
import { Link } from "react-router";
import { ErrorAlert } from "@/components/common/ErrorAlert";
import { MoneyText } from "@/components/common/MoneyText";
import { Skeleton } from "@/components/ui/skeleton";
import { useSaleDebts } from "@/features/sales/queries";

/**
 * Khối "Công nợ chưa thu" của trang Hôm nay (FR-SAL-07): "3 giao dịch · 4.500.000 ₫", chạm mở danh sách công nợ.
 * Trang ghép khối chỉ hiện khối này cho Chủ hộ, TV+TC.
 */
export function DebtsCard() {
  const debts = useSaleDebts();

  return (
    <section className="flex flex-col gap-2">
      {debts.isPending ? (
        <Skeleton className="h-20 w-full rounded-xl" />
      ) : debts.isError ? (
        <ErrorAlert error={debts.error} onRetry={() => void debts.refetch()} />
      ) : (
        <Link to="/debts" className="block rounded-xl hover:ring-1 hover:ring-primary">
          <StatTile
            label={<h2>Công nợ chưa thu</h2>}
            illustration="statMoney"
            value={<MoneyText amount={debts.data.totalOutstanding} className="whitespace-normal" />}
            note={
              <span className="flex flex-wrap items-center justify-between gap-2 text-sm">
                {debts.data.totalCount ? debts.data.totalCount + " giao dịch" : "Không còn công nợ chưa thu."}
                <span className="inline-flex items-center gap-1 font-medium text-primary">
                  Xem danh sách <ChevronRightIcon aria-hidden className="size-4" />
                </span>
              </span>
            }
          />
        </Link>
      )}
    </section>
  );
}

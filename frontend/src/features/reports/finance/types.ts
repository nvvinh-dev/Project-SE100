import type { ReportFilter, ReportSeasonSummary } from "@/features/reports/common/types";
import type { ExpenseCategory, SalesChannel, SupplyGroup } from "@/lib/enums";

/** Bộ lọc của báo cáo chi phí - doanh thu (FR-RPT-01). */
export type FinanceReportQuery = ReportFilter;

export interface FinanceSupplyCostItem {
  group: SupplyGroup;
  amount: number;
}

export interface FinanceExpenseCostItem {
  category: ExpenseCategory;
  amount: number;
}

/** `channel = null`: giao dịch bán chỉ ghi khách hàng, không ghi kênh. */
export interface FinanceRevenueChannelItem {
  channel: SalesChannel | null;
  amount: number;
}

export interface FinanceSeasonItem {
  season: ReportSeasonSummary;
  supplyCost: number;
  expenseAmount: number;
  revenue: number;
  paidAmount: number;
  outstandingAmount: number;
  profit: number;
  /** Sản lượng thực tế cả mùa, theo `season.yieldUnit`. */
  actualYield: number;
  /** `null` khi sản lượng bằng 0 (FR-RPT-FIN-02). */
  costPerYieldUnit: number | null;
  costPerHectare: number | null;
}

export interface FinanceCashFlow {
  stockInAmount: number;
  expenseAmount: number;
  cashOut: number;
  cashIn: number;
  unpaidRevenue: number;
}

/** `month` dạng `yyyy-MM`. */
export interface FinanceMonthItem {
  month: string;
  revenue: number;
  cost: number;
}

export interface FinanceReportResponse {
  supplyCosts: FinanceSupplyCostItem[];
  expenseCosts: FinanceExpenseCostItem[];
  /** `null` khi đang lọc theo mùa vụ, thửa hoặc cây trồng (BR-RPT-13). */
  generalExpenseAmount: number | null;
  totalCost: number;
  revenueByChannel: FinanceRevenueChannelItem[];
  totalRevenue: number;
  seasons: FinanceSeasonItem[];
  cancelledSeasons: FinanceSeasonItem[];
  closedProfit: number;
  provisionalProfit: number;
  cashFlow: FinanceCashFlow;
  monthly: FinanceMonthItem[];
  /**
   * Giá trị vật tư còn trong kho tại thời điểm xem, không theo bộ lọc (FR-RPT-FIN-07, BR-RPT-14).
   * Backend chỉ trả khi người xem được xem giá trị kho (Chủ hộ, TV+Kho).
   */
  stockValue?: number;
}

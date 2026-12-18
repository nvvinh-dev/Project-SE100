// Minh họa đồng ruộng tự vẽ (D-58), dùng chung cho mọi màn hình. Hình chỉ để trang trí: đặt alt="" và không chứa chữ, số liệu.
import emptyUrl from "@/assets/illustrations/empty.svg";
import fieldSceneUrl from "@/assets/illustrations/field-scene.svg";
import logoUrl from "@/assets/illustrations/logo.svg";
import statMoneyUrl from "@/assets/illustrations/stat-money.svg";
import statSeasonsUrl from "@/assets/illustrations/stat-seasons.svg";
import statStockUrl from "@/assets/illustrations/stat-stock.svg";
import statTasksUrl from "@/assets/illustrations/stat-tasks.svg";

export const illustrations = {
  /** Biểu tượng ứng dụng cạnh tên "Sổ Tay Nhà Nông". */
  logo: logoUrl,
  /** Cánh đồng, nhà, sông: trang đăng nhập, đăng ký, banner trang Hôm nay. */
  fieldScene: fieldSceneUrl,
  /** Trạng thái trống. */
  empty: emptyUrl,
  /** Ô thống kê theo chủ đề: việc, mùa vụ, kho, tiền. */
  statTasks: statTasksUrl,
  statSeasons: statSeasonsUrl,
  statStock: statStockUrl,
  statMoney: statMoneyUrl,
} as const;

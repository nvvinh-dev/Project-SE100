import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { getHousehold } from "@/features/households/api";
import { householdKeys } from "@/features/households/queries";
import { createPlot, getPlot, getPlots, updatePlot } from "@/features/plots/api";
import type { PlotQuery, UpdatePlotRequest } from "@/features/plots/types";
import { ACCESS, canAccess } from "@/lib/auth/access";
import { useCurrentUser } from "@/lib/auth/use-current-user";

export const plotKeys = {
  all: ["plots"] as const,
  list: (query: PlotQuery) => [...plotKeys.all, "list", query] as const,
  detail: (id: string) => [...plotKeys.all, "detail", id] as const,
};

export function usePlots(query: PlotQuery) {
  return useQuery({
    queryKey: plotKeys.list(query),
    queryFn: () => getPlots(query),
    // Giữ trang cũ trong lúc tải trang mới, để danh sách không nháy về khung xám mỗi lần lọc, chuyển trang.
    placeholderData: keepPreviousData,
  });
}

/**
 * Hệ số "1 sào = bao nhiêu m²" của hộ (FR-HH-10), `null` khi hộ chưa khai báo hoặc chưa tải xong.
 * Nhân công không xem diện tích thửa (BR-USR-14) và không đọc được thông tin hộ nên không gọi API.
 */
export function useSaoAreaM2(): number | null {
  const { data: user } = useCurrentUser();
  const household = useQuery({
    queryKey: householdKeys.detail(),
    queryFn: getHousehold,
    enabled: user !== undefined && canAccess(user, ACCESS.household),
    select: (data) => data.saoAreaM2,
  });
  return household.data ?? null;
}

export function usePlot(id: string) {
  return useQuery({ queryKey: plotKeys.detail(id), queryFn: () => getPlot(id) });
}

export function useCreatePlot() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: createPlot,
    // Danh sách, số thửa ở trang "Hôm nay" đều nằm dưới plotKeys.all.
    onSuccess: () => queryClient.invalidateQueries({ queryKey: plotKeys.all }),
  });
}

export function useUpdatePlot(id: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: UpdatePlotRequest) => updatePlot(id, request),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: plotKeys.all }),
  });
}

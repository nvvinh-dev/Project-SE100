import { useEffect, useMemo } from "react";
import { useSearchParams } from "react-router";
import { Combobox, type ComboboxOption } from "@/components/common/Combobox";
import { Button } from "@/components/ui/button";
import { useSeason, useSeasonOptions } from "@/features/seasons/queries";
import type { SeasonOperation, SeasonOptionItem } from "@/features/seasons/types";
import { seasonStatusLabels } from "@/lib/enum-labels";
import type { ExtraPermission } from "@/lib/enums";
import { formatSeasonName } from "@/lib/format";

export interface SeasonSelectProps {
  id: string;
  value: string;
  onChange: (seasonId: string, option?: SeasonOptionItem) => void;
  /**
   * Loại thao tác để lọc mùa vụ theo trạng thái (BR-SEA-10) và phạm vi (BR-USR-13).
   * Để trống khi dùng làm ô lọc (lấy mọi trạng thái, mở rộng theo quyền Kho/TC).
   */
  operation?: SeasonOperation;
  /** Quyền bổ sung dùng để mở rộng phạm vi (BR-USR-13) khi không truyền operation. */
  permission?: ExtraPermission;
  invalid?: boolean;
  disabled?: boolean;
  required?: boolean;
  placeholder?: string;
  /** Dùng làm bộ lọc: dòng trống chọn được, mang nhãn này (ví dụ "Tất cả mùa vụ"). Form nhập liệu để trống. */
  emptyLabel?: string;
  /**
   * Bật nạp chi tiết khi giá trị chọn không nằm trong danh sách lựa chọn hợp lệ.
   * Chỉ nên bật khi sửa bản ghi cũ (mùa vụ đã đóng/hủy sau khi ghi), KHÔNG bật cho form tạo mới
   * để tránh chọn mùa vụ không hợp lệ qua tham số `?seasonId=`.
   */
  allowInactiveFallback?: boolean;
}

/**
 * Ô chọn mùa vụ dùng chung với `Combobox` (FR-SEA-11).
 * Tự nhận `?seasonId=` trên đường dẫn và tự chọn khi chỉ còn một mùa vụ hợp lệ ở chế độ form.
 */
export function SeasonSelect({
  id,
  value,
  onChange,
  operation,
  permission,
  invalid = false,
  disabled = false,
  placeholder = "Chọn mùa vụ",
  emptyLabel,
  allowInactiveFallback = false,
}: SeasonSelectProps) {
  const [searchParams] = useSearchParams();
  const querySeasonId = searchParams.get("seasonId");

  const seasonOptions = useSeasonOptions({ operation, permission });
  const allOptions = useMemo(() => seasonOptions.data ?? [], [seasonOptions.data]);

  const isFilterMode = emptyLabel !== undefined;

  // Tự động nhận ?seasonId= hoặc tự chọn khi chỉ còn đúng 1 mùa vụ hợp lệ ở chế độ form.
  useEffect(() => {
    if (disabled || value || seasonOptions.isPending || allOptions.length === 0) {
      return;
    }

    if (querySeasonId) {
      const matchingOption = allOptions.find((opt) => opt.id === querySeasonId);
      if (matchingOption) {
        onChange(matchingOption.id, matchingOption);
        return;
      }
    }

    if (!isFilterMode && allOptions.length === 1) {
      onChange(allOptions[0].id, allOptions[0]);
    }
  }, [disabled, value, querySeasonId, isFilterMode, seasonOptions.isPending, allOptions, onChange]);

  const selectedFromAll = allOptions.find((opt) => opt.id === value);

  // Chỉ gọi API chi tiết khi allowInactiveFallback được bật (ví dụ khi sửa bản ghi cũ).
  const shouldFetchFallback = allowInactiveFallback && !seasonOptions.isPending && !selectedFromAll && Boolean(value);
  const singleSeason = useSeason(shouldFetchFallback ? value : "");

  const options = useMemo<ComboboxOption[]>(() => {
    const mapped: ComboboxOption[] = allOptions.map((opt) => {
      const baseLabel = formatSeasonName(opt, { withStartDate: true });
      return {
        value: opt.id,
        label: baseLabel,
        code: opt.code,
        description: opt.status === "InProgress" ? undefined : seasonStatusLabels[opt.status],
      };
    });

    if (isFilterMode) {
      return [{ value: "", label: emptyLabel }, ...mapped];
    }
    return mapped;
  }, [allOptions, isFilterMode, emptyLabel]);

  const selectedLabel = selectedFromAll
    ? formatSeasonName(selectedFromAll, { withStartDate: true })
    : singleSeason.data
      ? `${formatSeasonName(singleSeason.data, { withStartDate: true })} (${seasonStatusLabels[singleSeason.data.status]})`
      : undefined;

  function handleSelect(nextId: string) {
    const selectedOption = allOptions.find((opt) => opt.id === nextId);
    onChange(nextId, selectedOption);
  }

  return (
    <div className="flex flex-col gap-2">
      <Combobox
        id={id}
        value={value}
        onChange={handleSelect}
        options={options}
        selectedLabel={selectedLabel}
        selectedCode={selectedFromAll?.code ?? singleSeason.data?.code}
        placeholder={isFilterMode ? emptyLabel : placeholder}
        searchPlaceholder="Tìm theo tên hoặc mã"
        emptyText="Không có mùa vụ phù hợp."
        loading={seasonOptions.isPending}
        disabled={disabled}
        invalid={invalid}
      />

      {seasonOptions.isError && (
        <div className="flex items-center justify-between text-xs text-destructive">
          <span>Không thể tải danh sách mùa vụ.</span>
          <Button
            type="button"
            variant="link"
            size="sm"
            className="h-auto p-0 text-xs text-destructive underline hover:text-destructive/80"
            onClick={() => void seasonOptions.refetch()}
          >
            Thử lại
          </Button>
        </div>
      )}
    </div>
  );
}

import { SearchXIcon } from "lucide-react";
import type { ReactNode } from "react";
import { illustrations } from "@/assets/illustrations";
import { Button } from "@/components/ui/button";

type EmptyStateProps =
  | {
      /** Một câu giải thích, ví dụ "Chưa có mùa vụ nào. Tạo mùa vụ đầu tiên để bắt đầu theo dõi." */
      message: string;
      /** Nút tạo mới; trang chỉ truyền khi người dùng có quyền. */
      action?: ReactNode;
      onClearFilters?: never;
    }
  | {
      /** Danh sách trống vì đang lọc: hiện "Không có kết quả phù hợp." và nút "Bỏ lọc". */
      onClearFilters: () => void;
      message?: never;
      action?: never;
    };

/** Danh sách trống (có minh họa nhỏ), hoặc lọc không ra kết quả. */
export function EmptyState(props: EmptyStateProps) {
  const filtered = props.onClearFilters !== undefined;

  return (
    <div className="flex flex-col items-center gap-3 rounded-xl border border-dashed bg-card px-4 py-10 text-center">
      {filtered ? (
        <SearchXIcon className="size-8 text-muted-foreground" aria-hidden />
      ) : (
        <img src={illustrations.empty} alt="" className="h-20 w-auto" />
      )}
      <p className="max-w-sm text-muted-foreground">{filtered ? "Không có kết quả phù hợp." : props.message}</p>
      {filtered ? (
        <Button variant="outline" onClick={props.onClearFilters}>
          Bỏ lọc
        </Button>
      ) : (
        props.action
      )}
    </div>
  );
}

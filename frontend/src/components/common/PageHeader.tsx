import { ChevronLeftIcon } from "lucide-react";
import { type ReactNode, useContext } from "react";
import { createPortal } from "react-dom";
import { Link } from "react-router";
import { PageTitleContext, useFormNavigation } from "@/app/layouts/page-context";
import { buttonVariants } from "@/components/ui/button";
import { DropdownMenuTriggerContainer } from "@/components/ui/dropdown-menu-context";

interface PageHeaderProps {
  title: ReactNode;
  code?: string | null;
  /** Dòng mô tả ngắn dưới tiêu đề. */
  description?: ReactNode;
  /** Trang chi tiết, form: đường dẫn của nút quay lại. */
  backTo?: string;
  /** Nút chính của trang danh sách ("Thêm thửa đất") hoặc menu `⋯` của trang chi tiết; ẩn khi không có quyền. */
  action?: ReactNode;
}

export function PageHeader({ title, code, description, backTo, action }: PageHeaderProps) {
  const slot = useContext(PageTitleContext);
  const { onLinkClick } = useFormNavigation();
  const heading = (
    <>
      {backTo && (
        <Link to={backTo} onClick={onLinkClick} aria-label="Quay lại" className={buttonVariants({ variant: "ghost", size: "icon", className: "-ml-2" })}>
          <ChevronLeftIcon />
        </Link>
      )}
      <h1 className="line-clamp-2 min-w-0 flex-1 text-lg leading-tight font-semibold break-words md:text-xl" title={typeof title === "string" ? title : undefined}>
        {title}
      </h1>
    </>
  );

  return (
    <>
      {slot && createPortal(heading, slot)}
      {(code || description || action) && (
        <div className="flex flex-wrap items-center gap-2 has-[>:only-child:empty]:hidden">
          {(code || description) && (
            <div className="min-w-0 flex-1 space-y-1 text-sm text-muted-foreground">
              {code && <p className="font-mono break-all">{code}</p>}
              {description && <p>{description}</p>}
            </div>
          )}
          {action && (
            <div className="ml-auto empty:hidden">
              <DropdownMenuTriggerContainer value={slot}>{action}</DropdownMenuTriggerContainer>
            </div>
          )}
        </div>
      )}
    </>
  );
}

import { ArrowUpDownIcon, EllipsisVerticalIcon, PackageMinusIcon, PackagePlusIcon, PencilIcon } from "lucide-react";
import type { ReactNode } from "react";
import { Link, useParams } from "react-router";
import { NotFoundPage } from "@/app/pages/NotFoundPage";
import { ErrorAlert } from "@/components/common/ErrorAlert";
import { LoadingState } from "@/components/common/LoadingState";
import { MoneyText } from "@/components/common/MoneyText";
import { PageHeader } from "@/components/common/PageHeader";
import { PermissionGate, PermissionHint } from "@/components/common/PermissionGate";
import { QuantityText } from "@/components/common/QuantityText";
import { StatusBadge } from "@/components/common/StatusBadge";
import { Button } from "@/components/ui/button";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import { StockLevelBadge } from "@/features/supplies/components/StockLevelBadge";
import { SupplyStockHistory } from "@/features/supplies/components/SupplyStockHistory";
import { useSupply } from "@/features/supplies/queries";
import { ApiError } from "@/lib/api-error";
import { ACCESS, canAccess, missingPermissionFor } from "@/lib/auth/access";
import { useCurrentUser } from "@/lib/auth/use-current-user";
import { supplyGroupLabels } from "@/lib/enum-labels";

/** `/supplies/:id`: chi tiết vật tư, kèm lịch sử giao dịch của riêng vật tư đó với Chủ hộ, TV+Kho. */
export function SupplyDetailPage() {
  const { id = "" } = useParams();
  const supply = useSupply(id);
  const { data: user } = useCurrentUser();
  const canEdit = user !== undefined && canAccess(user, ACCESS.owner);
  const canSeePrices = user !== undefined && canAccess(user, ACCESS.stockManager);
  const missingStock = user !== undefined ? missingPermissionFor(user, ACCESS.stockManager) : null;

  if (supply.isPending) {
    return <LoadingState variant="detail" />;
  }

  if (supply.isError) {
    // BR-GEN-02: vật tư của hộ khác cũng trả NOT_FOUND, hiện như không tồn tại.
    return supply.error instanceof ApiError && supply.error.code === "NOT_FOUND" ? (
      <NotFoundPage />
    ) : (
      <ErrorAlert error={supply.error} onRetry={() => void supply.refetch()} />
    );
  }

  const data = supply.data;

  return (
    <div className="flex flex-col gap-6">
      <PageHeader
        title={data.name}
        description={data.code}
        backTo="/supplies"
        action={
          // Thao tác phụ nằm trong menu ⋯; thiếu quyền bổ sung thì hiện mờ kèm lý do, bị chặn vì vai trò thì ẩn.
          <PermissionGate allowed={canEdit || canSeePrices || missingStock !== null}>
            <DropdownMenu>
              <DropdownMenuTrigger asChild>
                <Button variant="ghost" size="icon" aria-label="Thao tác khác">
                  <EllipsisVerticalIcon />
                </Button>
              </DropdownMenuTrigger>
              <DropdownMenuContent align="end">
                {canSeePrices && (
                  <>
                    <DropdownMenuItem asChild className="min-h-11">
                      <Link to={`/stock/out?supplyId=${data.id}`}>
                        <PackageMinusIcon />
                        Xuất kho
                      </Link>
                    </DropdownMenuItem>
                    <DropdownMenuItem asChild className="min-h-11">
                      <Link to={`/stock/adjust?supplyId=${data.id}`}>
                        <ArrowUpDownIcon />
                        Điều chỉnh tồn
                      </Link>
                    </DropdownMenuItem>
                  </>
                )}
                {missingStock && (
                  <>
                    <DropdownMenuItem disabled className="min-h-11">
                      <PackageMinusIcon />
                      Xuất kho
                    </DropdownMenuItem>
                    <DropdownMenuItem disabled className="min-h-11">
                      <ArrowUpDownIcon />
                      Điều chỉnh tồn
                    </DropdownMenuItem>
                    <PermissionHint permission={missingStock} className="px-2 pb-1" />
                  </>
                )}
                {canEdit && (
                  <DropdownMenuItem asChild className="min-h-11">
                    <Link to={`/supplies/${data.id}/edit`}>
                      <PencilIcon />
                      Sửa vật tư
                    </Link>
                  </DropdownMenuItem>
                )}
              </DropdownMenuContent>
            </DropdownMenu>
          </PermissionGate>
        }
      />

      {/* Nhập kho là thao tác hay dùng nhất ở trang này nên làm nút chính ở đầu trang (tối đa một nút chính);
          vật tư ngừng sử dụng không nhập được (BR-GEN-13). */}
      {data.status === "Active" && (
        <PermissionGate allowed={canSeePrices} missingPermission={missingStock} className="sm:self-start">
          <Button asChild className="min-h-11 sm:self-start">
            <Link to={`/stock/in?supplyId=${data.id}`}>
              <PackagePlusIcon data-icon="inline-start" />
              Nhập kho
            </Link>
          </Button>
        </PermissionGate>
      )}

      <section className="flex flex-col gap-4 rounded-lg border p-4">
        <div className="flex flex-wrap items-center gap-2">
          <StatusBadge kind="RecordStatus" value={data.status} />
          <StockLevelBadge stockQuantity={data.stockQuantity} minStockLevel={data.minStockLevel} />
        </div>
        <dl className="grid gap-x-6 gap-y-3 sm:grid-cols-2">
          <InfoRow label="Tồn hiện tại">
            <QuantityText value={data.stockQuantity} unit={data.unit} />
          </InfoRow>
          <InfoRow label="Ngưỡng tồn tối thiểu">
            <QuantityText value={data.minStockLevel} unit={data.unit} />
          </InfoRow>
          <InfoRow label="Nhóm">{supplyGroupLabels[data.group]}</InfoRow>
          {canSeePrices && (
            <>
              <InfoRow label="Giá nhập tham khảo">
                {data.referencePrice === undefined ? "—" : <MoneyText amount={data.referencePrice} />}
              </InfoRow>
              <InfoRow label="Giá vốn bình quân">
                {data.averageUnitCost === undefined ? "—" : <MoneyText amount={data.averageUnitCost} />}
              </InfoRow>
              <InfoRow label="Giá trị kho">
                {data.averageUnitCost === undefined ? (
                  "—"
                ) : (
                  <MoneyText amount={data.stockQuantity * data.averageUnitCost} />
                )}
              </InfoRow>
            </>
          )}
          <InfoRow label="Ghi chú" wide>
            {data.note ?? "—"}
          </InfoRow>
        </dl>
      </section>

      {/* Lịch sử giao dịch có đơn giá, giá trị nên chỉ Chủ hộ, TV+Kho thấy. */}
      {canSeePrices && <SupplyStockHistory supplyId={data.id} />}
    </div>
  );
}

function InfoRow({ label, wide = false, children }: { label: string; wide?: boolean; children: ReactNode }) {
  return (
    <div className={wide ? "sm:col-span-2" : undefined}>
      <dt className="text-sm text-muted-foreground">{label}</dt>
      <dd className="break-words whitespace-pre-line">{children}</dd>
    </div>
  );
}

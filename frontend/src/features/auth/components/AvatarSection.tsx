import { ImagePlusIcon, Loader2Icon, Trash2Icon } from "lucide-react";
import { useEffect, useRef, useState, type ChangeEvent } from "react";
import { ConfirmDialog } from "@/components/common/ConfirmDialog";
import { ErrorAlert } from "@/components/common/ErrorAlert";
import { UserAvatar } from "@/components/common/UserAvatar";
import { Button } from "@/components/ui/button";
import { FieldError } from "@/components/ui/field";
import { useRemoveAvatar, useUploadAvatar } from "@/features/auth/queries";
import { ApiError } from "@/lib/api-error";
import type { CurrentUserResponse } from "@/lib/auth/types";
import { AVATAR_MAX_BYTES, checkImageFiles, IMAGE_CONTENT_TYPES } from "@/lib/image-files";

/**
 * Khối ảnh đại diện ở `/account` (FR-AUTH-08, UC-AUTH-06): chọn ảnh từ máy hoặc máy ảnh của điện thoại, xem trước rồi lưu;
 * gỡ ảnh khi đã có. Lỗi hiện dưới khối và ảnh cũ giữ nguyên.
 */
export function AvatarSection({ user }: { user: CurrentUserResponse }) {
  const inputRef = useRef<HTMLInputElement>(null);
  const [selected, setSelected] = useState<File | null>(null);
  const [checkError, setCheckError] = useState<string | null>(null);
  const [confirmingRemove, setConfirmingRemove] = useState(false);
  const upload = useUploadAvatar();
  const remove = useRemoveAvatar();
  const pending = upload.isPending || remove.isPending;

  function handleSelect(event: ChangeEvent<HTMLInputElement>) {
    const file = event.target.files?.[0];
    // Xóa để chọn lại đúng tệp vừa bỏ vẫn kích hoạt sự kiện change.
    event.target.value = "";
    if (!file) {
      return;
    }
    upload.reset();
    remove.reset();
    const { accepted, error } = checkImageFiles([file], {
      currentCount: 0,
      maxCount: 1,
      maxBytes: AVATAR_MAX_BYTES,
      sizeLabel: "Ảnh đại diện",
    });
    setCheckError(error);
    setSelected(accepted[0] ?? null);
  }

  function handleSave() {
    if (!selected) {
      return;
    }
    upload.mutate(selected, {
      onSuccess: () => setSelected(null),
      onError: (error) => {
        // UC-AUTH-06: tệp không hợp lệ thì hiện lại ảnh cũ để chọn lại.
        if (error instanceof ApiError && error.code === "FILE_INVALID") {
          setSelected(null);
        }
      },
    });
  }

  function handleRemove() {
    setCheckError(null);
    upload.reset();
    remove.mutate(undefined, { onSettled: () => setConfirmingRemove(false) });
  }

  const mutationError = upload.error ?? remove.error;
  // FILE_INVALID, VALIDATION_ERROR gắn vào ô `file`: hiện câu của backend dưới khối như lỗi kiểm tra sơ bộ.
  const fieldError = mutationError instanceof ApiError ? mutationError.fieldErrors.file?.[0] : undefined;
  const message = checkError ?? fieldError;

  return (
    <div className="flex flex-col gap-4">
      <div className="flex flex-wrap items-center gap-4">
        {selected ? (
          <SelectedPreview file={selected} />
        ) : (
          <UserAvatar fullName={user.fullName} userId={user.id} avatarVersion={user.avatarVersion} size="xl" />
        )}

        <input
          ref={inputRef}
          type="file"
          accept={IMAGE_CONTENT_TYPES.join(",")}
          className="sr-only"
          tabIndex={-1}
          aria-hidden
          disabled={pending}
          onChange={handleSelect}
        />

        <div className="flex flex-wrap gap-2">
          {selected ? (
            <>
              <Button type="button" className="min-h-11" disabled={pending} onClick={handleSave}>
                {upload.isPending && <Loader2Icon data-icon="inline-start" className="animate-spin" />}
                Lưu ảnh
              </Button>
              <Button
                type="button"
                variant="outline"
                className="min-h-11"
                disabled={pending}
                onClick={() => {
                  setSelected(null);
                  upload.reset();
                }}
              >
                Quay lại
              </Button>
            </>
          ) : (
            <>
              <Button
                type="button"
                variant="outline"
                className="min-h-11"
                disabled={pending}
                onClick={() => inputRef.current?.click()}
              >
                <ImagePlusIcon data-icon="inline-start" />
                Đổi ảnh
              </Button>
              {user.avatarVersion && (
                <Button
                  type="button"
                  variant="outline"
                  className="min-h-11"
                  disabled={pending}
                  onClick={() => setConfirmingRemove(true)}
                >
                  <Trash2Icon data-icon="inline-start" />
                  Gỡ ảnh
                </Button>
              )}
            </>
          )}
        </div>
      </div>

      {message ? <FieldError>{message}</FieldError> : mutationError && <ErrorAlert error={mutationError} />}

      <ConfirmDialog
        open={confirmingRemove}
        onOpenChange={setConfirmingRemove}
        title="Gỡ ảnh đại diện?"
        description="Ảnh bị xóa khỏi tài khoản; mọi người sẽ thấy chữ cái đầu của họ tên bạn."
        confirmLabel="Gỡ ảnh"
        pending={remove.isPending}
        destructive
        onConfirm={handleRemove}
      />
    </div>
  );
}

/** Ảnh vừa chọn, chưa lưu. Gán object URL trong effect để bước dọn thu hồi đúng URL đã tạo. */
function SelectedPreview({ file }: { file: File }) {
  const imageRef = useRef<HTMLImageElement>(null);

  useEffect(() => {
    const image = imageRef.current;
    if (!image) {
      return;
    }
    const objectUrl = URL.createObjectURL(file);
    image.src = objectUrl;
    return () => {
      image.removeAttribute("src");
      URL.revokeObjectURL(objectUrl);
    };
  }, [file]);

  return <img ref={imageRef} alt="Ảnh đại diện mới (chưa lưu)" className="size-24 shrink-0 rounded-full border object-cover" />;
}

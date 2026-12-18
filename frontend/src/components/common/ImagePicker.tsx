import { ImagePlusIcon, XIcon } from "lucide-react";
import { useEffect, useId, useRef, useState, type ChangeEvent } from "react";
import { Button } from "@/components/ui/button";
import { FieldError } from "@/components/ui/field";
import { checkImageFiles, IMAGE_CONTENT_TYPES } from "@/lib/image-files";

interface ImagePickerProps {
  /** Các ảnh đang chọn; component không tự giữ, để form giữ ảnh khi gửi lỗi. */
  value: File[];
  onChange: (files: File[]) => void;
  maxCount: number;
  maxBytes: number;
  /** Đầu câu báo quá dung lượng, ví dụ "Ảnh đại diện", "Mỗi ảnh minh chứng". */
  sizeLabel: string;
  /** Lỗi của backend cho trường ảnh (`FILE_INVALID`), hiện dưới ô chọn ảnh. */
  error?: string;
  disabled?: boolean;
  /** Chữ trên nút chọn ảnh. */
  buttonLabel?: string;
}

/**
 * Chọn 0 đến `maxCount` ảnh từ máy hoặc máy ảnh của điện thoại, xem trước, bỏ từng ảnh. Kiểm tra sơ bộ định dạng,
 * dung lượng, số ảnh trước khi gửi (BR-GEN-16); backend vẫn kiểm tra lại theo nội dung tệp.
 */
export function ImagePicker({
  value,
  onChange,
  maxCount,
  maxBytes,
  sizeLabel,
  error,
  disabled = false,
  buttonLabel = "Chọn ảnh",
}: ImagePickerProps) {
  const inputId = useId();
  const inputRef = useRef<HTMLInputElement>(null);
  const [checkError, setCheckError] = useState<string | null>(null);
  const canAdd = value.length < maxCount;

  function handleSelect(event: ChangeEvent<HTMLInputElement>) {
    const selected = Array.from(event.target.files ?? []);
    // Xóa để chọn lại đúng tệp vừa bỏ vẫn kích hoạt sự kiện change.
    event.target.value = "";
    if (selected.length === 0) {
      return;
    }
    const { accepted, error: message } = checkImageFiles(selected, {
      currentCount: value.length,
      maxCount,
      maxBytes,
      sizeLabel,
    });
    setCheckError(message);
    if (accepted.length > 0) {
      onChange([...value, ...accepted]);
    }
  }

  function handleRemove(index: number) {
    setCheckError(null);
    onChange(value.filter((_, i) => i !== index));
  }

  const message = checkError ?? error;

  return (
    <div className="flex flex-col gap-2">
      {value.length > 0 && (
        <ul className="grid grid-cols-3 gap-2 sm:grid-cols-5">
          {value.map((file, index) => (
            <li key={`${index}-${file.name}-${file.size}-${file.lastModified}`} className="relative aspect-square overflow-hidden rounded-lg border bg-muted">
              <FilePreview file={file} alt={`Ảnh ${index + 1}`} />
              <Button
                type="button"
                variant="secondary"
                size="icon"
                className="absolute top-1 right-1 size-11 rounded-full bg-background/90"
                aria-label={`Bỏ ảnh ${index + 1}`}
                disabled={disabled}
                onClick={() => handleRemove(index)}
              >
                <XIcon />
              </Button>
              <span className="sr-only">{file.name}</span>
            </li>
          ))}
        </ul>
      )}

      {canAdd && (
        <div>
          <input
            ref={inputRef}
            id={inputId}
            type="file"
            accept={IMAGE_CONTENT_TYPES.join(",")}
            multiple={maxCount > 1}
            className="sr-only"
            tabIndex={-1}
            disabled={disabled}
            onChange={handleSelect}
          />
          <Button
            type="button"
            variant="outline"
            className="min-h-11"
            disabled={disabled}
            aria-describedby={message ? `${inputId}-error` : undefined}
            onClick={() => inputRef.current?.click()}
          >
            <ImagePlusIcon data-icon="inline-start" />
            {buttonLabel}
          </Button>
        </div>
      )}

      {message && (
        <div id={`${inputId}-error`}>
          <FieldError>{message}</FieldError>
        </div>
      )}
    </div>
  );
}

/**
 * Ảnh xem trước của một tệp đã chọn. Gán object URL thẳng vào thẻ ảnh trong effect để bước dọn thu hồi đúng URL đã tạo
 * khi ảnh bị bỏ, khi gỡ component.
 */
function FilePreview({ file, alt }: { file: File; alt: string }) {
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

  return <img ref={imageRef} alt={alt} className="size-full object-cover" />;
}

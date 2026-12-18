/** Kiểu ảnh được nhận (BR-GEN-16). Backend vẫn kiểm tra lại theo nội dung tệp; ở đây chỉ để báo lỗi sớm. */
export const IMAGE_CONTENT_TYPES = ["image/jpeg", "image/png", "image/webp"] as const;

const MEGABYTE = 1024 * 1024;

export const AVATAR_MAX_BYTES = 2 * MEGABYTE;
export const EVIDENCE_MAX_BYTES = 5 * MEGABYTE;
export const MAX_EVIDENCE_PHOTOS = 5;

/** Phần thông tin tệp cần để kiểm tra; `File` của trình duyệt có đủ. */
export interface ImageFileInfo {
  type: string;
  size: number;
}

export interface ImageFileLimits {
  /** Số ảnh đã chọn trước lần chọn này. */
  currentCount: number;
  maxCount: number;
  maxBytes: number;
  /** Đầu câu báo quá dung lượng, ví dụ "Ảnh đại diện", "Mỗi ảnh minh chứng". */
  sizeLabel: string;
}

export interface ImageFileCheck<T> {
  /** Các tệp hợp lệ, theo thứ tự đã chọn, không vượt số ảnh còn được chọn. */
  accepted: T[];
  /** Câu lỗi đầu tiên gặp phải, cùng câu với backend; `null` khi mọi tệp hợp lệ. */
  error: string | null;
}

/** `2 MB`, `1,5 MB`. */
export function formatMegabytes(bytes: number): string {
  return `${new Intl.NumberFormat("vi-VN", { maximumFractionDigits: 1 }).format(bytes / MEGABYTE)} MB`;
}

/**
 * Kiểm tra sơ bộ các ảnh vừa chọn theo BR-GEN-16: định dạng, dung lượng, số ảnh. Giữ các ảnh hợp lệ, bỏ ảnh lỗi,
 * để người dùng không phải chọn lại từ đầu.
 */
export function checkImageFiles<T extends ImageFileInfo>(
  selected: readonly T[],
  limits: ImageFileLimits,
): ImageFileCheck<T> {
  const accepted: T[] = [];
  let error: string | null = null;
  const remaining = Math.max(limits.maxCount - limits.currentCount, 0);

  for (const file of selected) {
    if (!(IMAGE_CONTENT_TYPES as readonly string[]).includes(file.type)) {
      error ??= "Chỉ nhận ảnh JPEG, PNG hoặc WebP.";
    } else if (file.size > limits.maxBytes) {
      error ??= `${limits.sizeLabel} tối đa ${formatMegabytes(limits.maxBytes)}.`;
    } else if (accepted.length >= remaining) {
      error ??= `Chỉ chọn được tối đa ${limits.maxCount} ảnh.`;
    } else {
      accepted.push(file);
    }
  }

  return { accepted, error };
}

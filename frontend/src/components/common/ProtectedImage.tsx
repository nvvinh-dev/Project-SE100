import { useQuery } from "@tanstack/react-query";
import { useEffect, useRef, type ReactNode } from "react";
import { apiClient } from "@/lib/api-client";
import { cn } from "@/lib/utils";

// Query key của ảnh. `AuthProvider` bỏ mọi query khi đăng nhập, đăng xuất, nên ảnh của phiên trước không còn trong bộ nhớ.
const protectedImageKeys = {
  all: ["protected-image"] as const,
  image: (src: string, version: string | null | undefined) => [...protectedImageKeys.all, src, version ?? null] as const,
};

interface ProtectedImageProps {
  /** Đường dẫn API tương đối, ví dụ `/avatars/<id>`; không bao giờ là địa chỉ của kho lưu tệp. */
  src: string;
  /** Đổi giá trị thì tải lại ảnh (ví dụ `avatarVersion`); giữ nguyên thì dùng lại ảnh đã tải. */
  version?: string | null;
  alt: string;
  className?: string;
  /** Hiện khi đang tải, khi không có ảnh hoặc không tải được. */
  fallback?: ReactNode;
  /** BR-TSK-18: kiểm tra lại quyền khi mở ảnh minh chứng, kể cả khi vừa xem ảnh thu nhỏ. */
  verifyAccess?: boolean;
}

/**
 * Ảnh riêng tư đọc qua `apiClient`: thẻ `<img src="/api/...">` không gửi được access token (chỉ nằm trong bộ nhớ),
 * nên tải ảnh dạng blob rồi hiện bằng object URL, và thu hồi URL khi đổi ảnh hoặc gỡ component.
 */
export function ProtectedImage({ src, version, alt, className, fallback = null, verifyAccess = false }: ProtectedImageProps) {
  const query = useQuery({
    queryKey: protectedImageKeys.image(src, version),
    // Trình duyệt lưu ảnh theo URL trong một giờ, nên phiên bản phải có cả trong URL.
    queryFn: async ({ signal }) => {
      const response = await apiClient.get<Blob>(src, {
        responseType: "blob",
        params: version ? { v: version } : undefined,
        signal,
        headers: verifyAccess ? { "Cache-Control": "no-cache" } : undefined,
      });
      return response.data;
    },
    staleTime: verifyAccess ? 0 : Number.POSITIVE_INFINITY,
    gcTime: verifyAccess ? 0 : undefined,
  });
  const data = verifyAccess && (query.isFetching || query.isError) ? undefined : query.data;
  const imageRef = useRef<HTMLImageElement>(null);

  // Gán object URL thẳng vào thẻ ảnh trong effect: effect có bước dọn để thu hồi đúng URL đã tạo khi ảnh đổi, khi gỡ.
  useEffect(() => {
    const image = imageRef.current;
    if (!data || !image) {
      return;
    }
    const objectUrl = URL.createObjectURL(data);
    image.src = objectUrl;
    return () => {
      image.removeAttribute("src");
      URL.revokeObjectURL(objectUrl);
    };
  }, [data]);

  if (!data) {
    if (verifyAccess && query.isFetching) return <span role="status">Đang tải ảnh…</span>;
    return fallback;
  }
  return <img ref={imageRef} alt={alt} className={cn("object-cover", className)} />;
}

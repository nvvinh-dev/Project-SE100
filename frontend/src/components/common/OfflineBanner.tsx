import { WifiOffIcon } from "lucide-react";
import { useLayoutEffect, useRef, useSyncExternalStore } from "react";
import { OFFLINE_ERROR_MESSAGE } from "@/lib/api-error";

function subscribeOnline(onChange: () => void) {
  window.addEventListener("online", onChange);
  window.addEventListener("offline", onChange);
  return () => {
    window.removeEventListener("online", onChange);
    window.removeEventListener("offline", onChange);
  };
}

function useIsOnline() {
  return useSyncExternalStore(subscribeOnline, () => navigator.onLine);
}

/** Dải thông báo dính đầu trang khi mất mạng; gắn một lần ở gốc ứng dụng. */
export function OfflineBanner() {
  const online = useIsOnline();
  const banner = useRef<HTMLDivElement>(null);

  // Khi phóng to chữ, thông báo có thể xuống dòng. Thanh trên và menu trái phải cùng dịch xuống.
  useLayoutEffect(() => {
    const element = banner.current;
    if (!element) return;
    const style = document.documentElement.style;
    const measure = () => style.setProperty("--offline-height", `${element.offsetHeight}px`);
    measure();
    const observer = new ResizeObserver(measure);
    observer.observe(element);
    return () => {
      observer.disconnect();
      style.removeProperty("--offline-height");
    };
  }, [online]);

  if (online) {
    return null;
  }

  return (
    <div
      ref={banner}
      role="status"
      className="sticky top-0 z-50 flex items-center justify-center gap-2 bg-amber-100 px-4 py-2 text-center text-sm font-medium text-amber-900"
    >
      <WifiOffIcon className="size-4 shrink-0" aria-hidden />
      {OFFLINE_ERROR_MESSAGE}
    </div>
  );
}

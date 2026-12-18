import { createContext } from "react";

/** Cho phép đặt nút mở menu ở thanh tiêu đề mà vẫn giữ ngữ cảnh quyền của trang. */
export const DropdownMenuTriggerContainer = createContext<HTMLElement | null>(null);

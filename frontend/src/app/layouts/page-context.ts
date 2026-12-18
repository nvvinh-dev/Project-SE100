import { createContext, useContext, type MouseEvent, type RefObject } from "react";
import { useNavigate } from "react-router";

export const PageTitleContext = createContext<HTMLDivElement | null>(null);

export type LeaveGuard = (leave: () => void) => void;
export const FormLeaveContext = createContext<RefObject<LeaveGuard | null> | null>(null);

/** Chỉ hỏi khi người dùng rời form qua khung chung. Sau khi lưu, mỗi trang tự điều hướng như cũ. */
export function useFormNavigation() {
  const guardRef = useContext(FormLeaveContext);
  const navigate = useNavigate();

  function leaveForm(leave: () => void) {
    if (guardRef?.current) {
      guardRef.current(leave);
    } else {
      leave();
    }
  }

  function onLinkClick(event: MouseEvent<HTMLAnchorElement>) {
    const modified = event.metaKey || event.ctrlKey || event.altKey || event.shiftKey;
    if (!guardRef?.current || event.defaultPrevented || event.button !== 0 || modified) {
      return;
    }

    event.preventDefault();
    const { pathname, search, hash } = event.currentTarget;
    leaveForm(() => void navigate({ pathname, search, hash }));
  }

  return { leaveForm, onLinkClick };
}

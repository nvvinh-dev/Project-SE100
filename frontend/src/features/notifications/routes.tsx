import type { RouteObject } from "react-router";
import type { RouteHandle } from "@/app/route-handle";
import { NotificationListPage } from "@/features/notifications/pages/NotificationListPage";
import { ACCESS } from "@/lib/auth/access";

export const notificationRoutes: RouteObject[] = [
  { path: "/notifications", element: <NotificationListPage />, handle: { access: ACCESS.everyone } satisfies RouteHandle },
];

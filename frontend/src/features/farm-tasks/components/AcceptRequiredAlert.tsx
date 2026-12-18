import { CircleAlertIcon, HandIcon } from "lucide-react";
import { Alert, AlertDescription, AlertTitle } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";

interface AcceptRequiredAlertProps {
  /** Câu hiển thị: câu cố định khi mở trang, hoặc nguyên văn `detail` của lỗi TASK_NOT_ACCEPTED. */
  message: string;
  pending: boolean;
  onAccept: () => void;
}

/** Khung nhắc người được giao phải nhận việc trước khi tự ghi kết quả (BR-TSK-16). */
export function AcceptRequiredAlert({ message, pending, onAccept }: AcceptRequiredAlertProps) {
  return (
    <Alert className="border-amber-300 bg-amber-50 text-amber-900">
      <CircleAlertIcon />
      <AlertTitle className="leading-snug">{message}</AlertTitle>
      <AlertDescription>
        {/* type="button": khung nằm trong trang có form, không được gửi form. */}
        <Button type="button" className="mt-2" disabled={pending} onClick={onAccept}>
          <HandIcon data-icon="inline-start" />
          Nhận việc
        </Button>
      </AlertDescription>
    </Alert>
  );
}

import { describe, expect, it } from "vitest";
import { AVATAR_MAX_BYTES, checkImageFiles, EVIDENCE_MAX_BYTES, formatMegabytes } from "@/lib/image-files";

const jpeg = (size = 1000) => ({ type: "image/jpeg", size });
const avatarLimits = { currentCount: 0, maxCount: 1, maxBytes: AVATAR_MAX_BYTES, sizeLabel: "Ảnh đại diện" };
const evidenceLimits = { currentCount: 0, maxCount: 5, maxBytes: EVIDENCE_MAX_BYTES, sizeLabel: "Mỗi ảnh minh chứng" };

describe("formatMegabytes", () => {
  it("in số MB kiểu Việt Nam", () => {
    expect(formatMegabytes(2 * 1024 * 1024)).toBe("2 MB");
    expect(formatMegabytes(1.5 * 1024 * 1024)).toBe("1,5 MB");
  });
});

describe("checkImageFiles", () => {
  it("nhận JPEG, PNG, WebP trong giới hạn", () => {
    const files = [jpeg(), { type: "image/png", size: 10 }, { type: "image/webp", size: 10 }];

    expect(checkImageFiles(files, evidenceLimits)).toEqual({ accepted: files, error: null });
  });

  it("bỏ tệp không phải ảnh, giữ ảnh hợp lệ, báo cùng câu với backend", () => {
    const pdf = { type: "application/pdf", size: 10 };
    const png = { type: "image/png", size: 10 };

    expect(checkImageFiles([pdf, png], evidenceLimits)).toEqual({
      accepted: [png],
      error: "Chỉ nhận ảnh JPEG, PNG hoặc WebP.",
    });
  });

  it("ảnh đại diện quá 2 MB bị bỏ; đúng 2 MB được nhận", () => {
    expect(checkImageFiles([jpeg(AVATAR_MAX_BYTES + 1)], avatarLimits)).toEqual({
      accepted: [],
      error: "Ảnh đại diện tối đa 2 MB.",
    });
    expect(checkImageFiles([jpeg(AVATAR_MAX_BYTES)], avatarLimits).error).toBeNull();
  });

  it("không vượt số ảnh còn được chọn", () => {
    const files = [jpeg(1), jpeg(2), jpeg(3)];

    expect(checkImageFiles(files, { ...evidenceLimits, currentCount: 3 })).toEqual({
      accepted: [files[0], files[1]],
      error: "Chỉ chọn được tối đa 5 ảnh.",
    });
    expect(checkImageFiles(files, { ...evidenceLimits, currentCount: 5 }).accepted).toEqual([]);
  });

  it("báo lỗi đầu tiên gặp phải", () => {
    const result = checkImageFiles([jpeg(EVIDENCE_MAX_BYTES + 1), { type: "text/plain", size: 1 }], evidenceLimits);

    expect(result.error).toBe("Mỗi ảnh minh chứng tối đa 5 MB.");
  });
});

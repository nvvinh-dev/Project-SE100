import { describe, expect, it } from "vitest";
import { foldSearchText, matchesSearch } from "@/lib/search";

describe("foldSearchText", () => {
  it("bỏ dấu, đổi đ thành d, chữ thường", () => {
    expect(foldSearchText("  Đất Phù Sa ")).toBe("dat phu sa");
  });
});

describe("matchesSearch", () => {
  it("khớp không phân biệt dấu và hoa thường", () => {
    expect(matchesSearch("Bán hàng", "ban")).toBe(true);
    expect(matchesSearch("Nhật ký thao tác", "NHAT KY")).toBe(true);
    expect(matchesSearch("Công nợ", "kho")).toBe(false);
  });

  it("chuỗi rỗng khớp mọi nhãn", () => {
    expect(matchesSearch("Vật tư", "  ")).toBe(true);
  });
});

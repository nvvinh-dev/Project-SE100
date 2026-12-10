/** Bỏ dấu tiếng Việt và chữ hoa để so khớp ô tìm kiếm: "Bán hàng" khớp "ban hang", "BÁN". */
export function foldSearchText(text: string): string {
  return text.normalize("NFD").replace(/\p{Diacritic}/gu, "").replace(/đ/g, "d").replace(/Đ/g, "D").toLowerCase().trim();
}

/** Nhãn có chứa chuỗi tìm kiếm không, không phân biệt dấu và hoa thường; chuỗi rỗng thì khớp mọi nhãn. */
export function matchesSearch(label: string, query: string): boolean {
  return foldSearchText(label).includes(foldSearchText(query));
}

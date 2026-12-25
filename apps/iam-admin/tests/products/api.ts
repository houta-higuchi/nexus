import { adminApi } from '#/api/admin';

export interface Product {
  allowedActions: string[];
  costAmount?: null | number;
  customerPhone?: null | string;
  name: string;
}

export function getProducts(page: number, take: number) {
  return adminApi<{ items: Product[]; total: number }>(
    `products/cards?skip=${(page - 1) * take}&take=${take}`,
  );
}

export function getProduct(name: string) {
  return adminApi<Product>(`products/cards/${encodeURIComponent(name)}`);
}

export function loadForEdit(name: string) {
  return adminApi<string>(`products/edit/${encodeURIComponent(name)}`);
}

export interface ProductExport {
  fields: string[];
  total: number;
  items: Partial<Omit<Product, 'allowedActions'>>[];
}

export function getExportOptions() {
  return adminApi<ProductExport>('products/export?options=true');
}

export function exportProducts(fields: string[]) {
  const query = new URLSearchParams();
  for (const field of fields) query.append('field', field);
  return adminApi<ProductExport>(`products/export?${query}`);
}

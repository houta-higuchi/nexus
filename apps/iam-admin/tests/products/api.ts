import { adminApi } from '#/api/admin';

export interface Product {
  allowedActions: string[];
  costAmount?: null | number;
  customerPhone?: null | string;
  name: string;
}

export interface ProductCardPage {
  items: Product[];
  total: number;
  costQueries: ('filter' | 'sort' | 'aggregate')[];
  costTotal?: number;
  costGroupCount?: number;
}

export interface ProductQuery {
  minCost?: number;
  actions?: string[];
}

export function getProducts(page: number, take: number, values: ProductQuery) {
  const query = new URLSearchParams({ skip: String((page - 1) * take), take: String(take) });
  if (values.minCost != null) query.set('minCost', String(values.minCost));
  for (const action of ['sort', 'aggregate', 'group']) {
    if (values.actions?.includes(action)) query.set(action, 'costAmount');
  }
  return adminApi<ProductCardPage>(`products/cards?${query}`);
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

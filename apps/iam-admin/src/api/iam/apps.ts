import { requestClient } from '#/api/request';

export interface AppDto {
  id: string;
  name: string;
  code: string;
  url: string;
  description: null | string;
  createdAt: string;
  updatedAt: string;
}

export interface AppListParams {
  page?: number;
  pageSize?: number;
  keyword?: string;
}

export interface AppListResult {
  items: AppDto[];
  total: number;
  page: number;
  pageSize: number;
}

export interface CreateAppRequest {
  name: string;
  code: string;
  url: string;
  description?: null | string;
}

export interface UpdateAppRequest {
  name: string;
  code: string;
  url: string;
  description?: null | string;
}

export function listAppsApi(params: AppListParams) {
  return requestClient.get<AppListResult>('/apps', { params });
}

export function createAppApi(data: CreateAppRequest) {
  return requestClient.post<AppDto>('/apps', data);
}

export function getAppApi(id: string) {
  return requestClient.get<AppDto>(`/apps/${encodeURIComponent(id)}`);
}

export function updateAppApi(id: string, data: UpdateAppRequest) {
  return requestClient.put<AppDto>(`/apps/${encodeURIComponent(id)}`, data);
}

export function deleteAppApi(id: string) {
  return requestClient.delete<null>(`/apps/${encodeURIComponent(id)}`);
}

import { requestClient } from '#/api/request';

export interface UserDto {
  id: string;
  username: string;
  displayName: string;
  enabled: boolean;
  createdAt: string;
  updatedAt: string;
}

export interface UserListParams {
  page?: number;
  pageSize?: number;
  keyword?: string;
}

export interface UserListResult {
  items: UserDto[];
  total: number;
  page: number;
  pageSize: number;
}

export interface CreateUserRequest {
  username: string;
  displayName: string;
  password: string;
  enabled?: boolean;
}

export interface UpdateUserRequest {
  displayName: string;
  enabled: boolean;
}

export interface ResetPasswordRequest {
  newPassword: string;
}

export function listUsersApi(params: UserListParams) {
  return requestClient.get<UserListResult>('/users', { params });
}

export function createUserApi(data: CreateUserRequest) {
  return requestClient.post<UserDto>('/users', data);
}

export function getUserApi(id: string) {
  return requestClient.get<UserDto>(`/users/${encodeURIComponent(id)}`);
}

export function updateUserApi(id: string, data: UpdateUserRequest) {
  return requestClient.put<UserDto>(
    `/users/${encodeURIComponent(id)}`,
    data,
  );
}

export function deleteUserApi(id: string) {
  return requestClient.delete<null>(`/users/${encodeURIComponent(id)}`);
}

export function resetUserPasswordApi(id: string, data: ResetPasswordRequest) {
  return requestClient.post<null>(
    `/users/${encodeURIComponent(id)}/password`,
    data,
  );
}

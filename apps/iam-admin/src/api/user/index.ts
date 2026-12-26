import { adminApi, listAll } from '#/api/admin';

export interface User {
  canDelegate?: boolean;
  delegated?: boolean;
  creationTime?: string;
  allowedActions?: string[];
  maskedFields?: string[];
  writableFields?: string[];
  email?: null | string;
  id: string;
  isActive?: boolean;
  isLocked?: boolean;
  lastLoginTime?: null | string;
  lastModificationTime?: null | string;
  name: string;
  phoneNumber?: null | string;
  roles?: string[];
  userName?: string;
}

export interface UpdateUserInput {
  email: string;
  name: string;
  phoneNumber: string;
  userName: string;
}

export interface CreateUserInput extends UpdateUserInput {
  password: string;
}

export interface UserListQuery {
  page: number;
  pageSize: number;
  userName: string;
}

export function getUserList({ page, pageSize, userName }: UserListQuery) {
  const query = new URLSearchParams({
    page: String(page),
    pageSize: String(pageSize),
    userName,
  });
  return adminApi<{ items: User[]; total: number }>(`users?${query}`);
}

export function getUser(id: string) {
  return adminApi<User>(`users/${id}`);
}

function profile({ email, name, phoneNumber, userName }: Partial<UpdateUserInput>) {
  return { email, name, phoneNumber, userName };
}

export function createUser(input: CreateUserInput) {
  return adminApi('users', 'POST', { ...profile(input), password: input.password });
}

export function updateUser(id: string, input: Partial<UpdateUserInput>) {
  return adminApi(`users/${id}`, 'PUT', profile(input));
}

export function resetUserPassword(id: string, { password }: { password: string }) {
  return adminApi(`users/${id}/password`, 'PUT', { password });
}

export async function getRoleNames() {
  const roles = await listAll<{ name: string }>('roles');
  return roles.map(({ name }) => name);
}

export function setUserRoles(id: string, { roles }: { roles: string[] }) {
  return adminApi(`users/${id}/roles`, 'PUT', { roles });
}

export function setUserActive(id: string, { isActive }: { isActive: boolean }) {
  return adminApi(`users/${id}/active`, 'PUT', { isActive });
}

export function unlockUser(id: string) {
  return adminApi(`users/${id}/unlock`, 'PUT', {});
}

export function forceLogoutUser(id: string) {
  return adminApi(`users/${id}/force-logout`, 'POST');
}

export function deleteUser(id: string) {
  return adminApi(`users/${id}`, 'DELETE');
}

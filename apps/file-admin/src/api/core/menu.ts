import type { RouteRecordStringComponent } from '@vben/types';

/**
 * 菜单由前端路由模块静态生成；当前 IAM 后端不提供菜单接口。
 */
export async function getAllMenusApi(): Promise<RouteRecordStringComponent[]> {
  return [];
}

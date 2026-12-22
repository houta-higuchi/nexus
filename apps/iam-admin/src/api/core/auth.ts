export async function logoutApi() {
  const response = await fetch('/bff/logout', {
    headers: { 'X-Nexus-CSRF': '1' },
    method: 'POST',
  });
  if (!response.ok) throw new Error('退出失败');
}

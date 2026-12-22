export function createSsoLoginUrl() {
  const { pathname, search, hash } = window.location;
  return '/bff/login?' + new URLSearchParams({ returnUrl: pathname + search + hash });
}

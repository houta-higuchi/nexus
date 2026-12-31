import { adminSession, createAdminApp } from '@nexus/ai-api';
import { createToolCatalog, deviceQuery } from '@nexus/tool-core';

export default function startAdmin({ settings, https, request }) {
  const catalog = createToolCatalog();
  catalog.deploy(deviceQuery());
  return createAdminApp({ session: adminSession(settings, request), https, catalog });
}

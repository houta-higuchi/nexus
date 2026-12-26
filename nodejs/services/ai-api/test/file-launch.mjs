import { createAssistantApp, personalSession } from '@nexus/ai-api';
import { openFileLaunches } from '@nexus/assistant-core';

export default async ({ settings, https }) => {
  const store = openFileLaunches(settings.database, { tenant: 'isolated', assistantId: 'manual' });
  await store.migrate();
  return createAssistantApp({
    session: personalSession(settings), https, fileLaunches: { ...settings, ...settings.launch, store },
  });
};

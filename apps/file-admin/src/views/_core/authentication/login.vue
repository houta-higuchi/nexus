<script lang="ts" setup>
import { onMounted } from 'vue';
import { useRoute } from 'vue-router';

import { beginAuthorization } from '#/utils/oauth';

defineOptions({ name: 'Login' });

const route = useRoute();

async function redirectToSso() {
  const authorizeUrl = await beginAuthorization(route.fullPath);
  window.location.replace(authorizeUrl);
}

onMounted(() => {
  void redirectToSso();
});
</script>

<template>
  <div class="flex min-h-screen items-center justify-center p-4">
    <span class="text-muted-foreground text-sm">正在跳转到统一 SSO 登录...</span>
  </div>
</template>

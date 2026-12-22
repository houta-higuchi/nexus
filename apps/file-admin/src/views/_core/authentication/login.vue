<script setup lang="ts">
import { createSsoLoginUrl } from '#/utils/sso';
</script>
<template><a :href="createSsoLoginUrl()">统一登录</a></template>

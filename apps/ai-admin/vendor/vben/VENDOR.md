# AI Admin 私有 Vben Admin v5.7.0 副本

取自仓库中已有的 [v5.7.0 源码](../../../file-admin/vendor/vben/VENDOR.md)，[MIT 许可](LICENSE)。独立使用如下文件，未修改上游代码。升级时从相同版本同步全部文件并复测。

- `packages/effects/common-ui/src/components/page/{page.vue,index.ts,types.ts}` 放入 `page/`。
- `packages/@core/base/shared/src/constants/globals.ts` 与 `utils/cn.ts` 放入本目录，分别通过 TypeScript 与 Vite 别名解析 Page 所需的两个导出。
- `packages/@core/base/design/src/design-tokens/default.css` 提供默认主题。

直接编译组件源码，不依赖其他管理端、Monorepo 构建工具、stub 或模拟后端。

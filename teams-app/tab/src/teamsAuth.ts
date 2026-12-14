import { app, authentication } from '@microsoft/teams-js';

/**
 * 判断是否运行在 Teams 宿主中。
 * 本地浏览器预览时为 false，此时走用户名 / 密码登录，不伪造 SSO。
 */
export function isRunningInTeams(): boolean {
  return window.parent !== window || /Teams/i.test(navigator.userAgent);
}

/**
 * Teams SSO：从 Teams 客户端获取当前用户的 Entra ID Token。
 * 需要在 manifest 中声明 webApplicationInfo 与 identity 权限，且租户侧完成 Entra 应用配置。
 * 当前无租户，本函数只完成「获取 Token」这一半，后端 Entra Token 校验待租户接入。
 */
export async function getTeamsSsoToken(): Promise<string> {
  await app.initialize();
  return authentication.getAuthToken();
}

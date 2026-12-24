import { useCallback } from 'react';
import { Toast, ToastBody, ToastTitle, useToastController } from '@fluentui/react-components';

export const TOASTER_ID = 'opsdesk-toaster';

export type ToastIntent = 'success' | 'error' | 'warning' | 'info';

/** 统一 toast 封装：页面只需调用 notify('关闭成功', '工单 #1 状态 Closed')。 */
export function useNotify() {
  const { dispatchToast } = useToastController(TOASTER_ID);
  // 演示视频采集专用：无头 Edge 在 Fluent Toast 门户打开时，视频合成帧会偶发空白。
  // Playwright 采集脚本通过 addInitScript 设置 window.__OPSDESK_CAPTURE__ = true 关闭瞬时 toast；
  // 正常使用/E2E 不设置该标记，toast 行为不变。
  const captureMode = typeof window !== 'undefined' && (window as unknown as { __OPSDESK_CAPTURE__?: boolean }).__OPSDESK_CAPTURE__ === true;
  return useCallback(
    (title: string, body?: string, intent: ToastIntent = 'success') => {
      if (captureMode) {
        return;
      }
      dispatchToast(
        <Toast data-testid="app-toast">
          <ToastTitle>{title}</ToastTitle>
          {body ? <ToastBody>{body}</ToastBody> : null}
        </Toast>,
        { intent, timeout: intent === 'error' ? 6000 : 3500 },
      );
    },
    [dispatchToast, captureMode],
  );
}

import { useCallback } from 'react';
import { Toast, ToastBody, ToastTitle, useToastController } from '@fluentui/react-components';

export const TOASTER_ID = 'opsdesk-toaster';

export type ToastIntent = 'success' | 'error' | 'warning' | 'info';

/** 统一 toast 封装：页面只需调用 notify('关闭成功', '工单 #1 状态 Closed')。 */
export function useNotify() {
  const { dispatchToast } = useToastController(TOASTER_ID);
  return useCallback(
    (title: string, body?: string, intent: ToastIntent = 'success') => {
      dispatchToast(
        <Toast data-testid="app-toast">
          <ToastTitle>{title}</ToastTitle>
          {body ? <ToastBody>{body}</ToastBody> : null}
        </Toast>,
        { intent, timeout: intent === 'error' ? 6000 : 3500 },
      );
    },
    [dispatchToast],
  );
}

using System;

namespace UPandaGF
{
    /// <summary>模态面板的暂停、输入凭据和遮挡通知。凭据与本次打开记录绑定，不随实例入池。</summary>
    internal static class UIPanelModality
    {
        internal static void Acquire(PanelRecord record, IGameServices gameServices, ILogService log)
        {
            if (record == null || gameServices == null) return;
            if (record.pauseGame && gameServices.Pause != null)
            {
                try
                {
                    var lease = gameServices.Pause.Pause("UI:" + record.path);
                    if (record.state == PanelState.Open) record.pauseLease = lease;
                    else lease?.Dispose();
                }
                catch (Exception e) { log.LogException(e); }
            }
            if (record.state == PanelState.Open && record.modal && gameServices.Input != null)
            {
                try
                {
                    var lease = gameServices.Input.PushContext(InputContexts.UI);
                    if (record.state == PanelState.Open) record.inputLease = lease;
                    else lease?.Dispose();
                }
                catch (Exception e) { log.LogException(e); }
            }
        }

        internal static void Release(PanelRecord record, ILogService log)
        {
            if (record == null) return;
            if (record.paused) SetPaused(record, false, log);
            try { record.inputLease?.Dispose(); }
            catch (Exception e) { log.LogException(e); }
            try { record.pauseLease?.Dispose(); }
            catch (Exception e) { log.LogException(e); }
            record.inputLease = null;
            record.pauseLease = null;
        }

        internal static void SetPaused(PanelRecord record, bool paused, ILogService log)
        {
            if (record == null || record.paused == paused) return;
            record.paused = paused;

            if (record.group != null)
            {
                record.group.interactable = paused ? false : record.initialInteractable;
                record.group.blocksRaycasts = paused ? false : record.initialBlocksRaycasts;
            }

            if (record.openCompleted) NotifyPauseChanged(record, log);
        }

        internal static void NotifyPauseChanged(PanelRecord record, ILogService log)
        {
            if (record.panel == null) return;
            try
            {
                if (record.paused) record.panel.OnPause();
                else record.panel.OnResume();
            }
            catch (Exception e) { log.LogException(e); }
        }
    }
}

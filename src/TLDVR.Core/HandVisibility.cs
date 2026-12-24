using UnityEngine;
namespace TLDVR.FullBodyTrial {
    public sealed class HandVisibility {
        Renderer leased;
        public bool Suppress(Renderer live) {
            if(live==null || !live.enabled || !live.gameObject.activeInHierarchy) { Release();return false; }
            if(leased!=live) {
                Release();
                if(live.forceRenderingOff)return false;
                leased=live;
            }
            leased.forceRenderingOff=true;
            return true;
        }
        public void Release() {
            if(leased!=null)leased.forceRenderingOff=false;
            leased=null;
        }
    }
}

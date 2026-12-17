using SkillEditor.Data;
using UnityEngine;

namespace SkillEditor.Runtime
{
    public partial class GameplayAbilitySpec
    {
        Animation3DNodeData _spatialNode;
        SkillActor3D _actor3D;
        SkillAnimation3DPlayer _spatialPlayer;

        bool CanPlaySpatial()
        {
            _actor3D = Owner.Owner ? Owner.Owner.GetComponent<SkillActor3D>() : null;
            return _actor3D && _actor3D.isActiveAndEnabled && _actor3D.ActivePlayer == null &&
                _spatialNode.ValidateFor(_actor3D.model) == null;
        }

        void BeginSpatial()
        {
            var target = _context.MainTarget?.Owner;
            _spatialPlayer = new SkillAnimation3DPlayer(_spatialNode, _actor3D.model,
                target ? target.GetComponentsInChildren<Collider>() : null);
            _actor3D.ActivePlayer = _spatialPlayer;
            _spatialPlayer.MarkerReached += SpatialMarker;
            _spatialPlayer.Sampled += time =>
            {
                CheckTimeEffectTriggers(time);
                if (IsRunning) CheckTimeCueTriggers(time);
            };
        }

        void SpatialMarker(SkillAnimation3D.Marker marker, bool hit)
        {
            _context.SetCustomData("AnimationEvent", marker.eventName);
            _actor3D.Emit(marker.eventName);
        }

        void TickSpatial()
        {
            if (_spatialPlayer == null || !_spatialPlayer.IsValid || !_actor3D.isActiveAndEnabled)
            {
                Owner.EndAbility(this, true);
                return;
            }
            int end = _spatialNode.LastFrame;
            _spatialPlayer.AdvanceTo(Mathf.FloorToInt(_currentPlayTime * SkillConstants.DEFAULT_FPS + 0.0001f));
            if (IsRunning && _spatialPlayer.Frame == end)
                Owner.EndAbility(this);
        }

        void StopSpatial()
        {
            if (_actor3D && _actor3D.ActivePlayer == _spatialPlayer) _actor3D.ActivePlayer = null;
            _spatialPlayer?.Dispose();
            _spatialPlayer = null;
        }
    }
}

using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace TextStudio
{
    internal sealed partial class TextStudio2DStyleTable
    {
        const int MaximumLightingProfiles = 64;
        const int MaximumLightingGeneration = 0x00FFFFFF;

        sealed class SharedLight
        {
            internal TextStudio2DLightingProfile Profile;
            internal int Index, Generation, References;
        }

        Dictionary<TextStudio2DLightingProfile, SharedLight> _lights;
        SharedLight[] _slotLights;
        Stack<int> _freeLightIndices;
        int _nextLightIndex = MaximumStyles;
        int _lightingGeneration;
        int _lightingThread;
        SynchronizationContext _lightingContext;
        bool _warnedLightingCapacity;

        internal bool SetTypographyLighting(TextStudio2DStyleTableHandle handle, TextStudio2DLightingProfile profile)
        {
            if (_disposed || !IsCurrent(handle)) return false;
            SharedLight previous = _slotLights?[handle.Slot];
            if (profile == null)
            {
                if (previous == null) return false;
                ReleaseTypographyLighting(handle.Slot);
            }
            else
            {
                if (previous != null && ReferenceEquals(previous.Profile, profile)) return false;
                ReleaseTypographyLighting(handle.Slot);
                if (TryAcquireTypographyLighting(profile, out SharedLight shared))
                {
                    _slotLights ??= new SharedLight[MaximumStyles];
                    _slotLights[handle.Slot] = shared;
                    shared.References++;
                }
                else if (previous == null) return false;
            }

            TextStudio2DGpuStyleHeader header = _headerStorage.Data[handle.Slot];
            WriteLightingReference(handle.Slot, ref header);
            _headerStorage.Data[handle.Slot] = header;
            MarkDirty(handle.Slot);
            return true;
        }

        bool TryAcquireTypographyLighting(TextStudio2DLightingProfile profile, out SharedLight shared)
        {
            if (_lights != null && _lights.TryGetValue(profile, out shared)) return true;
            int index = _freeLightIndices != null && _freeLightIndices.Count > 0 ? _freeLightIndices.Peek() : _nextLightIndex;
            if (index >= MaximumStyles + MaximumLightingProfiles || !_headerStorage.TryEnsureCapacity(MaximumStyles + MaximumLightingProfiles))
            {
                if (!_warnedLightingCapacity)
                {
                    _warnedLightingCapacity = true;
                    Debug.LogWarning("[Text Studio] Shared 2D lighting capacity is unavailable. Affected text will use its style lighting.", profile);
                }
                shared = null;
                return false;
            }

            if (_freeLightIndices != null && _freeLightIndices.Count > 0) _freeLightIndices.Pop();
            else _nextLightIndex++;
            if (_lights == null)
            {
                _lights = new Dictionary<TextStudio2DLightingProfile, SharedLight>();
                _lightingThread = Thread.CurrentThread.ManagedThreadId;
                _lightingContext = SynchronizationContext.Current;
            }
            _lightingGeneration = _lightingGeneration % MaximumLightingGeneration + 1;
            shared = new SharedLight { Profile = profile, Index = index, Generation = _lightingGeneration };
            _lights.Add(profile, shared);
            profile.Changed += OnTypographyLightingChanged;
            PublishTypographyLighting(shared);
            return true;
        }

        void WriteLightingReference(int styleSlot, ref TextStudio2DGpuStyleHeader header)
        {
            SharedLight shared = _slotLights?[styleSlot];
            header.Program.z = shared?.Index ?? 0;
            header.Program.w = shared?.Generation ?? 0;
        }

        void ReleaseTypographyLighting(int styleSlot)
        {
            SharedLight shared = _slotLights?[styleSlot];
            if (shared == null) return;
            _slotLights[styleSlot] = null;
            if (--shared.References != 0) return;

            shared.Profile.Changed -= OnTypographyLightingChanged;
            _lights.Remove(shared.Profile);
            _headerStorage.Data[shared.Index] = default;
            MarkDirty(shared.Index);
            (_freeLightIndices ??= new Stack<int>()).Push(shared.Index);
        }

        void OnTypographyLightingChanged(TextStudio2DLightingProfile profile)
        {
            if (Thread.CurrentThread.ManagedThreadId == _lightingThread)
                RefreshTypographyLighting(profile);
            else
                _lightingContext?.Post(value => RefreshTypographyLighting((TextStudio2DLightingProfile)value), profile);
        }

        void RefreshTypographyLighting(TextStudio2DLightingProfile profile)
        {
            if (_disposed || !_lights.TryGetValue(profile, out SharedLight shared)) return;
            if (PublishTypographyLighting(shared)) FlushAndBind();
        }

        bool PublishTypographyLighting(SharedLight shared)
        {
            TextStudio2DLightingProfile profile = shared.Profile;
            Vector4 packed = profile != null && profile.IsAvailable && profile.OverrideLighting
                ? new Vector4(profile.Azimuth, profile.Elevation, profile.Intensity, shared.Generation)
                : default;
            if (_headerStorage.Data[shared.Index].Metadata.Equals(packed)) return false;
            _headerStorage.Data[shared.Index].Metadata = packed;
            MarkDirty(shared.Index);
            return true;
        }

        void DisposeTypographyLighting()
        {
            if (_lights == null) return;
            foreach (SharedLight shared in _lights.Values)
                shared.Profile.Changed -= OnTypographyLightingChanged;
            _lights.Clear();
            _slotLights = null;
            _freeLightIndices = null;
        }
    }
}

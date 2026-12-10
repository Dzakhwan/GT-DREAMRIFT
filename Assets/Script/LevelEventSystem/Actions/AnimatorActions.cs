using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Dreamrift.LevelEvents
{
    public enum LevelEventAnimatorParameterType
    {
        Trigger,
        ResetTrigger,
        Bool,
        Int,
        Float,
        PlayState
    }

    [Serializable]
    [LevelEventActionMenu("Animator/Set Parameter")]
    public class AnimatorParameterAction : LevelEventAction
    {
        [Tooltip("Objek yang punya Animator (dicari juga di child). Bisa objek hasil spawn (LastSpawned).")]
        [SerializeField] private LevelEventTarget target = new LevelEventTarget(LevelEventTargetSource.Explicit);
        [Tooltip("Jenis parameter. PlayState: langsung pindah ke state tertentu (crossfade).")]
        [SerializeField] private LevelEventAnimatorParameterType parameterType = LevelEventAnimatorParameterType.Trigger;
        [Tooltip("Nama parameter Animator (huruf besar/kecil berpengaruh), atau nama state untuk PlayState.")]
        [SerializeField] private string parameterName = string.Empty;
        [SerializeField] private bool boolValue = true;
        [SerializeField] private int intValue;
        [SerializeField] private float floatValue;

        [Header("Play State")]
        [Tooltip("Layer Animator untuk PlayState.")]
        [SerializeField, Min(0)] private int layer;
        [Tooltip("Durasi crossfade (detik) untuk PlayState.")]
        [SerializeField, Min(0f)] private float crossFadeDuration = 0.1f;

        [Header("Alur")]
        [Tooltip("Tunggu (detik) setelah parameter diset, mis. selama animasi auman/membuka diputar.")]
        [SerializeField, Min(0f)] private float waitAfter;

        public LevelEventTarget Target => target;

        public LevelEventAnimatorParameterType ParameterType
        {
            get => parameterType;
            set => parameterType = value;
        }

        public string ParameterName
        {
            get => parameterName;
            set => parameterName = value;
        }

        public float WaitAfter
        {
            get => waitAfter;
            set => waitAfter = Mathf.Max(0f, value);
        }

        public override IEnumerator Execute(LevelEventContext context)
        {
            GameObject targetObject = target.Resolve(context);
            if (targetObject == null)
            {
                context.Warn(this, $"Target '{target.Describe()}' tidak ditemukan. Dilewati.");
                yield break;
            }

            Animator animator = targetObject.GetComponentInChildren<Animator>();
            if (animator == null || animator.runtimeAnimatorController == null)
            {
                context.Warn(this, $"'{targetObject.name}' tidak punya Animator dengan Controller. Dilewati.");
                yield break;
            }

            if (!animator.isActiveAndEnabled)
            {
                context.Warn(this, $"Animator pada '{animator.name}' nonaktif. Dilewati.");
                yield break;
            }

            if (string.IsNullOrEmpty(parameterName))
            {
                context.Warn(this, "Nama parameter/state belum diisi. Dilewati.");
                yield break;
            }

            if (parameterType == LevelEventAnimatorParameterType.PlayState)
            {
                int hash = Animator.StringToHash(parameterName);
                if (layer >= animator.layerCount || !animator.HasState(layer, hash))
                {
                    context.Warn(this, $"State '{parameterName}' tidak ada di layer {layer} Animator '{animator.name}'. Dilewati.");
                    yield break;
                }

                animator.CrossFadeInFixedTime(hash, crossFadeDuration, layer);
            }
            else
            {
                AnimatorControllerParameterType expected = parameterType switch
                {
                    LevelEventAnimatorParameterType.Bool => AnimatorControllerParameterType.Bool,
                    LevelEventAnimatorParameterType.Int => AnimatorControllerParameterType.Int,
                    LevelEventAnimatorParameterType.Float => AnimatorControllerParameterType.Float,
                    _ => AnimatorControllerParameterType.Trigger
                };

                if (!HasParameter(animator, parameterName, expected))
                {
                    context.Warn(this, $"Parameter {expected} '{parameterName}' tidak ada di Animator '{animator.name}'. Dilewati.");
                    yield break;
                }

                switch (parameterType)
                {
                    case LevelEventAnimatorParameterType.Trigger: animator.SetTrigger(parameterName); break;
                    case LevelEventAnimatorParameterType.ResetTrigger: animator.ResetTrigger(parameterName); break;
                    case LevelEventAnimatorParameterType.Bool: animator.SetBool(parameterName, boolValue); break;
                    case LevelEventAnimatorParameterType.Int: animator.SetInteger(parameterName, intValue); break;
                    case LevelEventAnimatorParameterType.Float: animator.SetFloat(parameterName, floatValue); break;
                }
            }

            if (waitAfter > 0f)
                yield return context.Wait(waitAfter);
        }

        private static bool HasParameter(Animator animator, string name, AnimatorControllerParameterType type)
        {
            foreach (AnimatorControllerParameter parameter in animator.parameters)
            {
                if (parameter.name == name && parameter.type == type) return true;
            }

            return false;
        }

        public override void Validate(List<string> warnings)
        {
            if (target.IsNone || target.IsMisconfigured) warnings.Add("Target Animator belum diisi.");
            if (string.IsNullOrEmpty(parameterName)) warnings.Add("Nama parameter/state belum diisi.");

            GameObject explicitObject = target.Source == LevelEventTargetSource.Explicit ? target.ExplicitObject : null;
            if (explicitObject != null && explicitObject.GetComponentInChildren<Animator>(true) == null)
                warnings.Add($"'{explicitObject.name}' tidak punya Animator.");
        }

        public override string GetSummary()
        {
            string value = parameterType switch
            {
                LevelEventAnimatorParameterType.Bool => $" = {boolValue}",
                LevelEventAnimatorParameterType.Int => $" = {intValue}",
                LevelEventAnimatorParameterType.Float => $" = {floatValue}",
                _ => string.Empty
            };
            return $"{target.Describe()}: {parameterType} '{parameterName}'{value}";
        }
    }
}

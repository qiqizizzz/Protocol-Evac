/*
 * ┌──────────────────────────────────┐
 * │  描    述: 战斗 HUD 视图，负责第一人称战术信息、准星反馈与交互提示
 * │  类    名: UICombatHUD.cs
 * │  创    建: By qiqizizzz
 * └──────────────────────────────────┘
 */

using System.Collections;
using Framework.QTower.Common.Defines;
using Framework.QTower.View;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Utils.Find;

namespace UI.Combat
{
    public sealed class UICombatHUD : UIBase
    {
        private const string CROSSHAIR_PATH = "Panel_Crosshair";
        private const string CROSSHAIR_TOP_PATH = "Panel_Crosshair/Img_CrosshairTop";
        private const string CROSSHAIR_BOTTOM_PATH = "Panel_Crosshair/Img_CrosshairBottom";
        private const string CROSSHAIR_LEFT_PATH = "Panel_Crosshair/Img_CrosshairLeft";
        private const string CROSSHAIR_RIGHT_PATH = "Panel_Crosshair/Img_CrosshairRight";
        private const string CROSSHAIR_CENTER_PATH = "Panel_Crosshair/Img_CrosshairCenter";
        private const string HIT_MARKER_PATH = "Panel_HitMarker";
        private const string DAMAGE_INDICATOR_PATH = "Panel_DamageIndicator";
        private const string INTERACTION_HINT_TEXT_PATH = "Panel_InteractionHint/Txt_Interaction";
        private const string HEALTH_FILL_PATH = "Panel_Status/Panel_HealthBar/Img_HealthFill";
        private const string HEALTH_VALUE_PATH = "Panel_Status/Panel_Health/Txt_Health";
        private const string ARMOR_VALUE_PATH = "Panel_Status/Panel_Health/Txt_Armor";
        private const string STAMINA_FILL_PATH = "Panel_Status/Panel_SecondaryStatus/Panel_StaminaBar/Img_StaminaFill";
        private const string STANCE_VALUE_PATH = "Panel_Status/Txt_Stance";
        private const string WEAPON_NAME_PATH = "Panel_Weapon/Txt_WeaponName";
        private const string WEAPON_ICON_PATH = "Panel_Weapon/Img_Weapon";
        private const string MAGAZINE_VALUE_PATH = "Panel_Weapon/Panel_Ammo/Txt_Magazine";
        private const string RESERVE_VALUE_PATH = "Panel_Weapon/Panel_Ammo/Txt_Reserve";
        private const string FIRE_MODE_VALUE_PATH = "Panel_Weapon/Txt_FireMode";
        private const string HEADING_VALUE_PATH = "Panel_Compass/Txt_Heading";
        private const float INTERACTION_HINT_DURATION = 1.25f;
        private const float HIT_MARKER_DURATION = 0.14f;
        private const float DAMAGE_INDICATOR_DURATION = 0.45f;
        private const float CROSSHAIR_IDLE_GAP = 11f;
        private const float CROSSHAIR_AIM_GAP = 7f;

        private RectTransform m_crosshair;
        private RectTransform m_crosshairTop;
        private RectTransform m_crosshairBottom;
        private RectTransform m_crosshairLeft;
        private RectTransform m_crosshairRight;
        private Image m_crosshairCenter;
        private Image m_crosshairTopImage;
        private Image m_crosshairBottomImage;
        private Image m_crosshairLeftImage;
        private Image m_crosshairRightImage;
        private CanvasGroup m_hitMarker;
        private RectTransform m_damageIndicator;
        private CanvasGroup m_damageIndicatorGroup;
        private TMP_Text m_interactionHint;
        private Image m_healthFill;
        private TMP_Text m_healthValue;
        private TMP_Text m_armorValue;
        private Image m_staminaFill;
        private TMP_Text m_stanceValue;
        private TMP_Text m_weaponName;
        private Image m_weaponIcon;
        private TMP_Text m_magazineValue;
        private TMP_Text m_reserveValue;
        private TMP_Text m_fireModeValue;
        private TMP_Text m_headingValue;
        private Coroutine m_interactionHintRoutine;
        private Coroutine m_hitMarkerRoutine;
        private Coroutine m_damageIndicatorRoutine;

        [Header("准星")]
        [SerializeField] private Color CrosshairIdleColor = new Color(0.96f, 0.94f, 0.87f, 1f);
        [SerializeField] private Color CrosshairFocusColor = new Color(0.94f, 0.67f, 0.28f, 1f);

        [Header("状态")]
        [SerializeField] private Color HealthColor = Color.white;
        [SerializeField] private Color HealthCriticalColor = new Color(1f, 0.38f, 0.32f, 1f);
        [SerializeField] private Color AmmoColor = new Color(0.92f, 0.90f, 0.83f, 1f);
        [SerializeField] private Color AmmoWarningColor = new Color(0.94f, 0.67f, 0.28f, 1f);

        protected override void OnInit()
        {
            CacheReferences();

            SetHealth(100f, 100f);
            SetArmor(85f, 100f);
            SetStamina(100f, 100f);
            SetStance("站立");
            SetWeaponName("AK-47");
            SetAmmo(30, 120);
            SetFireMode("AUTO");
            SetHeading(0f);
            SetAimState(false);
            SetLootFocus(false);
            ClearInteractionHint();
            SetHitMarkerVisible(false);
            SetDamageIndicatorVisible(false);
        }

        /// <summary>
        /// 设置生命值显示
        /// </summary>
        /// <param name="current">当前生命值</param>
        /// <param name="max">最大生命值</param>
        public void SetHealth(float current, float max)
        {
            if (m_healthFill == null || m_healthValue == null)
                return;

            float safeMax = Mathf.Max(1f, max);
            float ratio = Mathf.Clamp01(current / safeMax);
            m_healthFill.fillAmount = ratio;
            m_healthFill.color = ratio <= 0.25f ? HealthCriticalColor : HealthColor;
            m_healthValue.text = $"{Mathf.CeilToInt(Mathf.Max(0f, current))}/{Mathf.CeilToInt(safeMax)}";
        }

        // 设置护甲数值显示
        public void SetArmor(float current, float max)
        {
            if (m_armorValue == null)
                return;

            float safeMax = Mathf.Max(1f, max);
            m_armorValue.text = $"护甲 {Mathf.RoundToInt(Mathf.Max(0f, current))}/{Mathf.RoundToInt(safeMax)}";
        }

        // 设置体力条显示
        public void SetStamina(float current, float max)
        {
            if (m_staminaFill == null)
                return;

            float safeMax = Mathf.Max(1f, max);
            m_staminaFill.fillAmount = Mathf.Clamp01(current / safeMax);
        }

        // 设置角色姿态文本
        public void SetStance(string stance)
        {
            if (m_stanceValue == null)
                return;

            m_stanceValue.text = string.IsNullOrEmpty(stance) ? "STAND" : stance.ToUpperInvariant();
        }

        // 设置当前武器名称
        public void SetWeaponName(string weaponName)
        {
            if (m_weaponName == null)
                return;

            m_weaponName.text = string.IsNullOrEmpty(weaponName) ? "UNARMED" : weaponName.ToUpperInvariant();
        }

        // 设置当前武器剪影
        public void SetWeaponIcon(Sprite weaponIcon)
        {
            if (m_weaponIcon == null)
                return;

            m_weaponIcon.sprite = weaponIcon;
            m_weaponIcon.enabled = weaponIcon != null;
        }

        // 设置弹匣与备弹数量
        public void SetAmmo(int magazine, int reserve)
        {
            if (m_magazineValue == null || m_reserveValue == null)
                return;

            int safeMagazine = Mathf.Max(0, magazine);
            m_magazineValue.text = safeMagazine.ToString("00");
            m_magazineValue.color = safeMagazine <= 5 ? AmmoWarningColor : AmmoColor;
            m_reserveValue.text = $"/ {Mathf.Max(0, reserve):000}";
        }

        // 设置武器开火模式
        public void SetFireMode(string fireMode)
        {
            if (m_fireModeValue == null)
                return;

            m_fireModeValue.text = string.IsNullOrEmpty(fireMode) ? "SEMI" : fireMode.ToUpperInvariant();
        }

        // 设置顶部方位角
        public void SetHeading(float degrees)
        {
            if (m_headingValue == null)
                return;

            float normalized = Mathf.Repeat(degrees, 360f);
            string cardinal = GetCardinalDirection(normalized);
            m_headingValue.text = $"{cardinal} {Mathf.RoundToInt(normalized):000}";
        }

        // 设置瞄准状态下的准星间距
        public void SetAimState(bool isAiming)
        {
            if (m_crosshairTop == null || m_crosshairBottom == null ||
                m_crosshairLeft == null || m_crosshairRight == null)
                return;

            float gap = isAiming ? CROSSHAIR_AIM_GAP : CROSSHAIR_IDLE_GAP;
            m_crosshairTop.anchoredPosition = new Vector2(0f, gap);
            m_crosshairBottom.anchoredPosition = new Vector2(0f, -gap);
            m_crosshairLeft.anchoredPosition = new Vector2(-gap, 0f);
            m_crosshairRight.anchoredPosition = new Vector2(gap, 0f);
        }

        // 刷新准星焦点颜色, 当前只区分可交互物资箱与普通瞄准
        public void SetLootFocus(bool hasFocus)
        {
            Color color = hasFocus ? CrosshairFocusColor : CrosshairIdleColor;
            if (m_crosshairCenter != null)
                m_crosshairCenter.color = color;

            if (m_crosshairTopImage != null)
                m_crosshairTopImage.color = color;

            if (m_crosshairBottomImage != null)
                m_crosshairBottomImage.color = color;

            if (m_crosshairLeftImage != null)
                m_crosshairLeftImage.color = color;

            if (m_crosshairRightImage != null)
                m_crosshairRightImage.color = color;
        }

        // 显示短暂命中反馈
        public void ShowHitMarker()
        {
            if (m_hitMarker == null)
                return;

            if (m_hitMarkerRoutine != null)
                StopCoroutine(m_hitMarkerRoutine);

            SetHitMarkerVisible(true);
            m_hitMarker.alpha = 1f;
            m_hitMarkerRoutine = StartCoroutine(FadeHitMarkerRoutine());
        }

        // 按屏幕方向角显示短暂受击反馈
        public void ShowDamageDirection(float screenAngle)
        {
            if (m_damageIndicator == null || m_damageIndicatorGroup == null)
                return;

            if (m_damageIndicatorRoutine != null)
                StopCoroutine(m_damageIndicatorRoutine);

            m_damageIndicator.localRotation = Quaternion.Euler(0f, 0f, screenAngle);
            SetDamageIndicatorVisible(true);
            m_damageIndicatorGroup.alpha = 1f;
            m_damageIndicatorRoutine = StartCoroutine(FadeDamageIndicatorRoutine());
        }

        // 显示短暂的交互结果提示, 新提示会覆盖旧提示并重新计时
        public void ShowInteractionHint(string message)
        {
            if (m_interactionHint == null || string.IsNullOrEmpty(message))
                return;

            if (m_interactionHintRoutine != null)
                StopCoroutine(m_interactionHintRoutine);

            m_interactionHint.text = message;
            m_interactionHint.transform.parent.gameObject.SetActive(true);
            m_interactionHintRoutine = StartCoroutine(HideInteractionHintRoutine());
        }

        protected override void OnDispose()
        {
            StopRoutine(ref m_interactionHintRoutine);
            StopRoutine(ref m_hitMarkerRoutine);
            StopRoutine(ref m_damageIndicatorRoutine);
        }

        protected override void SubscribeViewEvents()
        {
            RegisterEvent<bool>(EventDefines.LootFocusStateChanged, SetLootFocus);
            RegisterEvent<string>(EventDefines.InteractionHintRequested, ShowInteractionHint);
        }

        // 缓存 HUD 节点与组件
        private void CacheReferences()
        {
            m_crosshair = this.FindChildComponent<RectTransform>(CROSSHAIR_PATH);
            m_crosshairTop = this.FindChildComponent<RectTransform>(CROSSHAIR_TOP_PATH);
            m_crosshairBottom = this.FindChildComponent<RectTransform>(CROSSHAIR_BOTTOM_PATH);
            m_crosshairLeft = this.FindChildComponent<RectTransform>(CROSSHAIR_LEFT_PATH);
            m_crosshairRight = this.FindChildComponent<RectTransform>(CROSSHAIR_RIGHT_PATH);
            m_crosshairCenter = this.FindChildComponent<Image>(CROSSHAIR_CENTER_PATH);
            m_crosshairTopImage = this.FindChildComponent<Image>(CROSSHAIR_TOP_PATH);
            m_crosshairBottomImage = this.FindChildComponent<Image>(CROSSHAIR_BOTTOM_PATH);
            m_crosshairLeftImage = this.FindChildComponent<Image>(CROSSHAIR_LEFT_PATH);
            m_crosshairRightImage = this.FindChildComponent<Image>(CROSSHAIR_RIGHT_PATH);
            m_hitMarker = this.FindChildComponent<CanvasGroup>(HIT_MARKER_PATH);
            m_damageIndicator = this.FindChildComponent<RectTransform>(DAMAGE_INDICATOR_PATH);
            m_damageIndicatorGroup = this.FindChildComponent<CanvasGroup>(DAMAGE_INDICATOR_PATH);
            m_interactionHint = this.FindChildComponent<TMP_Text>(INTERACTION_HINT_TEXT_PATH);
            m_healthFill = this.FindChildComponent<Image>(HEALTH_FILL_PATH);
            m_healthValue = this.FindChildComponent<TMP_Text>(HEALTH_VALUE_PATH);
            m_armorValue = this.FindChildComponent<TMP_Text>(ARMOR_VALUE_PATH);
            m_staminaFill = this.FindChildComponent<Image>(STAMINA_FILL_PATH);
            m_stanceValue = this.FindChildComponent<TMP_Text>(STANCE_VALUE_PATH);
            m_weaponName = this.FindChildComponent<TMP_Text>(WEAPON_NAME_PATH);
            m_weaponIcon = this.FindChildComponent<Image>(WEAPON_ICON_PATH);
            m_magazineValue = this.FindChildComponent<TMP_Text>(MAGAZINE_VALUE_PATH);
            m_reserveValue = this.FindChildComponent<TMP_Text>(RESERVE_VALUE_PATH);
            m_fireModeValue = this.FindChildComponent<TMP_Text>(FIRE_MODE_VALUE_PATH);
            m_headingValue = this.FindChildComponent<TMP_Text>(HEADING_VALUE_PATH);
        }

        // 根据方位角返回罗盘方向缩写
        private string GetCardinalDirection(float degrees)
        {
            string[] directions = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
            int index = Mathf.RoundToInt(degrees / 45f) % directions.Length;
            return directions[index];
        }

        // 提示到时后清空文本并收起节点
        private IEnumerator HideInteractionHintRoutine()
        {
            yield return new WaitForSecondsRealtime(INTERACTION_HINT_DURATION);

            m_interactionHintRoutine = null;
            ClearInteractionHint();
        }

        // 命中标记淡出
        private IEnumerator FadeHitMarkerRoutine()
        {
            float elapsed = 0f;
            while (elapsed < HIT_MARKER_DURATION)
            {
                elapsed += Time.unscaledDeltaTime;
                m_hitMarker.alpha = 1f - Mathf.Clamp01(elapsed / HIT_MARKER_DURATION);
                yield return null;
            }

            m_hitMarkerRoutine = null;
            SetHitMarkerVisible(false);
        }

        // 受击方向标记淡出
        private IEnumerator FadeDamageIndicatorRoutine()
        {
            float elapsed = 0f;
            while (elapsed < DAMAGE_INDICATOR_DURATION)
            {
                elapsed += Time.unscaledDeltaTime;
                m_damageIndicatorGroup.alpha = 1f - Mathf.Clamp01(elapsed / DAMAGE_INDICATOR_DURATION);
                yield return null;
            }

            m_damageIndicatorRoutine = null;
            SetDamageIndicatorVisible(false);
        }

        // 设置命中标记显示状态
        private void SetHitMarkerVisible(bool isVisible)
        {
            if (m_hitMarker == null)
                return;

            m_hitMarker.alpha = isVisible ? 1f : 0f;
            m_hitMarker.gameObject.SetActive(isVisible);
        }

        // 设置受击方向标记显示状态
        private void SetDamageIndicatorVisible(bool isVisible)
        {
            if (m_damageIndicatorGroup == null)
                return;

            m_damageIndicatorGroup.alpha = isVisible ? 1f : 0f;
            m_damageIndicatorGroup.gameObject.SetActive(isVisible);
        }

        // 清空提示内容并隐藏节点
        private void ClearInteractionHint()
        {
            if (m_interactionHint == null)
                return;

            m_interactionHint.text = string.Empty;
            m_interactionHint.transform.parent.gameObject.SetActive(false);
        }

        // 停止指定协程并清空引用
        private void StopRoutine(ref Coroutine routine)
        {
            if (routine == null)
                return;

            StopCoroutine(routine);
            routine = null;
        }
    }
}

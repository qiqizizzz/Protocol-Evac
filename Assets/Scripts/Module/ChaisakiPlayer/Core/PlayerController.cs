/*
 * ┌──────────────────────────────────┐
 * │  描    述: 玩家控制器，负责玩家模块初始化与生命周期调度
 * │  类    名: PlayerController.cs
 * │  创    建: By qiqizizzz
 * └──────────────────────────────────┘
 */

using Framework.QTower.Controller;
using Framework.QTower.Common.Defines;
using Framework.QTower.Event;
using Module.Combat.Hitbox;
using Framework.Character.Runtime.Config;
using Module.ChaisakiPlayer.Context;
using Framework.Character.Runtime.Damage;
using Framework.Character.Runtime.Core.View;
using Framework.Character.Runtime.Interaction;
using Module.ChaisakiPlayer.HFSM.Config.Air;
using Module.ChaisakiPlayer.HFSM.Config.Move;
using Module.ChaisakiPlayer.HFSM;
using Module.ChaisakiPlayer.HFSM.Animation;
using Module.ChaisakiPlayer.HFSM.Animation.Controllers;
using Module.ChaisakiPlayer.HFSM.Factory;
using Module.ChaisakiPlayer.HFSM.Transition;
using Module.ChaisakiPlayer.HFSM.Transition.Controllers;
using Module.ChaisakiPlayer.Input;
using Framework.Character.Runtime.Skill;
using Framework.Character.Runtime.Skill.Core;
using TriInspector;
using UnityEngine;
using Utils.Find;
using Utils.log;

// 千咲复用 Character.Core 框架实现，保留原有类型名避免全量改名
using PlayerStateMachine = Framework.Character.HFSM.CharacterStateMachine<Module.ChaisakiPlayer.HFSM.PlayerStateId>;
using PlayerTransitionSelector = Framework.Character.Transition.CharacterTransitionSelector<Module.ChaisakiPlayer.HFSM.PlayerStateId, Module.ChaisakiPlayer.HFSM.Transition.PlayerTransitionPriority>;
using PlayerAnimResolver = Framework.Character.Animation.CharacterAnimResolver<Module.ChaisakiPlayer.HFSM.PlayerStateId, Module.ChaisakiPlayer.HFSM.Animation.PlayerAnimParams>;

namespace Module.ChaisakiPlayer.Core
{
    [RequireComponent(typeof(CharacterDamageReceiver))]
    public class PlayerController : MonoBehaviour, ICharacterInteractionQuery
    {
        #region 路径
        private const string VIEW_ROOT_PATH = "ViewRoot";
        private const string PLAYER_CAMERA_PATH = "ViewRoot/PlayerCamera";
        private const string MODEL_ROOT_MOTION_NODE_PATH = "Root";
        private const float INTERACTION_ORIGIN_HEIGHT = 1.2f;
        private const float MIN_FLAT_DIRECTION_SQR_MAGNITUDE = 0.0001f;
        #endregion

        #region 配置相关
        [LabelText("玩家配置")]
        [SerializeField] private PlayerSettingsSO Settings;
        #endregion
        
        // ==================== 状态机相关 ====================
        private Transform m_transform;
        private Animator m_animator;
        private PlayerMotor m_motor;
        private PlayerWeaponController m_weaponController;
        private CharacterViewController m_viewController;
        private PlayerStateMachine m_stateMachine;
        private CharacterController m_characterController;
        private Transform m_viewRoot;
        private Camera m_playerCamera;
        //context
        private PlayerContext m_context;
        private readonly ControllerManager m_controllerManager = new();
        //Anim
        private PlayerAnimWriter m_animWriter;
        private PlayerAnimController m_animController;
        private PlayerAnimResolver m_animResolver;
        private PlayerRootMotionReceiver m_rootMotionReceiver;
        //Transition
        private PlayerTransitionController m_transitionController;
        private PlayerTransitionSelector m_transitionSelector;
        //Input
        private PlayerInputReader m_inputReader;
        //Combat
        private CombatHitbox m_combatHitbox;
        private CharacterDamageReceiver m_damageReceiver;
        private PlayerDamageController m_damageController;
        //Skill
        private CharacterSkillController<PlayerStateId> m_skillController;

        // 对外提供玩家状态机的只读诊断入口
        public PlayerStateId CurrentStateId => m_stateMachine == null
            ? PlayerStateId.None
            : m_stateMachine.CurrentLeafStateId;

        // 对外提供玩家当前完整状态路径
        public System.Collections.Generic.IReadOnlyList<PlayerStateId> ActiveStatePath => m_stateMachine == null
            ? System.Array.Empty<PlayerStateId>()
            : m_stateMachine.ActiveStatePath;

        // 对外提供玩家本帧即将转换到的目标状态
        public PlayerStateId NextStateId => m_transitionSelector == null
            ? PlayerStateId.None
            : m_transitionSelector.GetNextTargetStateId();

        // 对外提供当前生命值的调试读取入口
        public float CurrentHealth => m_damageController == null ? 0f : m_damageController.CurrentHealth;

        // 对外提供 GM 无敌状态的调试读取入口
        public bool IsGmInvincible => m_damageController != null && m_damageController.IsGmInvincible;

        /// <summary>
        /// 解析世界交互查询的胸口原点、相机水平朝向与遮挡层
        /// </summary>
        /// <param name="origin">玩家胸口高度的世界坐标</param>
        /// <param name="forward">相机去掉俯仰后的水平朝向</param>
        /// <param name="obstacleMask">墙体遮挡检测层</param>
        public void ResolveInteractionQuery(out Vector3 origin, out Vector3 forward, out LayerMask obstacleMask)
        {
            origin = transform.position + Vector3.up * INTERACTION_ORIGIN_HEIGHT;

            Vector3 cameraForward = m_playerCamera.transform.forward;
            cameraForward.y = 0f;
            forward = cameraForward.sqrMagnitude > MIN_FLAT_DIRECTION_SQR_MAGNITUDE
                ? cameraForward.normalized
                : Vector3.forward;

            obstacleMask = Settings.ViewConfig.EnvironmentLayerMask;
        }
        
        #region 生命周期
        private void Awake()
        {
            FindReferences();
            CheckConfigs();

            InitCore();
            InitSkill();
            InitDamage();
            InitHFSM();
            InitAnim();
        }

        private void OnEnable()
        {
            EventManager.RegisterEvent(EventDefines.PlayerRetryRequested, HandlePlayerRetryRequested);
        }

        private void Update()
        {
            m_inputReader.Tick();
            m_viewController.Tick(Time.deltaTime);
            m_stateMachine.Tick(Time.deltaTime);
            m_transitionSelector.Tick();
            m_skillController.Tick(Time.deltaTime);
            m_weaponController.Tick();
            m_animWriter.Tick(Time.deltaTime);
        }

        private void FixedUpdate()
        {
            m_stateMachine.FixedTick(Time.fixedDeltaTime);
            m_motor.FixedTick(Time.fixedDeltaTime);
        }

        private void OnDisable()
        {
            EventManager.UnregisterEvent(EventDefines.PlayerRetryRequested, HandlePlayerRetryRequested);
        }

        private void OnDestroy()
        {
            m_controllerManager.Destroy();

            if (m_inputReader != null)
                m_inputReader.UnInit();

            if (m_damageReceiver != null)
                m_damageReceiver.OnDamageReceived -= HandleDamageReceived;
        }
        #endregion
        
        #region 初始化
        // 初始化玩家核心运行依赖
        private void InitCore()
        {
            m_context = new PlayerContext(m_transform);
            m_context.Movement.IsGrounded = m_characterController.isGrounded;
            if (m_context.Movement.IsGrounded)
                m_context.Movement.LastGroundedTime = Time.time;

            m_inputReader = new PlayerInputReader();
            m_inputReader.Init(m_context, Settings.InputConfig);

            m_motor = new PlayerMotor();
            m_motor.Init(m_characterController, m_context, Settings.MoveConfig, Settings.ViewConfig, Settings.AirConfig);

            m_weaponController.Init(m_context);

            m_viewController = m_controllerManager.Register(
                new CharacterViewController(m_context, Settings.ViewConfig, m_viewRoot, m_playerCamera));
        }

        // 初始化玩家技能总控
        private void InitSkill()
        {
            CharacterSkillController<PlayerStateId> skillController = new CharacterSkillController<PlayerStateId>(
                m_context, m_combatHitbox, gameObject, PlayerStateId.SkillNormalAttack);
            skillController.RegisterConfig(CharacterSkillType.NormalAttack, Settings.NormalAttackConfig);
            m_skillController = m_controllerManager.Register(skillController);
        }

        // 初始化玩家伤害接收与生命控制模块
        private void InitDamage()
        {
            if (Settings.DamageConfig == null)
            {
                QLog.Error("DamageConfig 未配置，玩家伤害模块无法正常运行");
                return;
            }

            if (Settings.StatsConfig == null)
            {
                QLog.Error("StatsConfig 未配置，玩家伤害模块无法正常运行");
                return;
            }

            if (m_damageReceiver == null)
            {
                QLog.Error("CharacterDamageReceiver 未找到，玩家无法接收 Combat 伤害");
                return;
            }

            m_damageController = new PlayerDamageController(m_context, Settings.StatsConfig, Settings.DamageConfig);
            m_damageReceiver.OnDamageReceived += HandleDamageReceived;
        }

        // 初始化玩家状态机与状态转换
        private void InitHFSM()
        {
            m_stateMachine = PlayerStateFactory.Create(m_context, Settings, m_skillController);

            m_transitionController = m_controllerManager.Register(
                new PlayerTransitionController(m_context, Settings.AirConfig, Settings.DodgeConfig, Settings.NormalAttackConfig));

            m_transitionSelector = new PlayerTransitionSelector(m_stateMachine, m_transitionController.Rules);
        }

        // 初始化玩家动画表现层
        private void InitAnim()
        {
            m_animController = m_controllerManager.Register(new PlayerAnimController(m_context));

            m_animResolver = new PlayerAnimResolver();
            m_animResolver.Init(m_stateMachine, m_animController.Handlers);

            m_animWriter = new PlayerAnimWriter();
            m_animWriter.Init(m_animator, m_stateMachine, m_animResolver, m_context);

            Transform rootMotionNode = m_animator.FindChild(MODEL_ROOT_MOTION_NODE_PATH);
            if (rootMotionNode == null)
                return;

            m_rootMotionReceiver = m_animator.GetComponent<PlayerRootMotionReceiver>();
            if (m_rootMotionReceiver == null)
                m_rootMotionReceiver = m_animator.gameObject.AddComponent<PlayerRootMotionReceiver>();

            m_rootMotionReceiver.Init(m_animator, rootMotionNode, m_context, Settings.AudioConfig);
        }

        #endregion

        // 查找玩家运行依赖引用
        private void FindReferences()
        {
            m_transform = transform;
            m_characterController = this.GetOwnerComponent<CharacterController>();
            m_animator = this.GetChildComponent<Animator>();
            m_combatHitbox = this.GetChildComponent<CombatHitbox>();
            m_damageReceiver = this.GetOwnerComponent<CharacterDamageReceiver>();
            m_weaponController = this.GetChildComponent<PlayerWeaponController>();
            m_viewRoot = this.FindChild(VIEW_ROOT_PATH);
            m_playerCamera = this.FindChildComponent<Camera>(PLAYER_CAMERA_PATH);
        }

        // 校验玩家配置引用，缺失时在控制台提示
        private void CheckConfigs()
        {
            if (Settings == null)
            {
                QLog.Warning("PlayerSettings 未配置，玩家模块无法正常运行");
                return;
            }

            if (Settings.AirConfig == null)
                QLog.Warning("AirConfig 未配置，空中模块可能无法正常运行");
            else if (Settings.AirConfig.StateClipCount != PlayerAirConfigSO.REQUIRED_STATE_CLIP_COUNT)
                QLog.Error("AirConfig 必须按 JumpBegin、FallLoop、FallEnd 顺序配置三段动画");

            if (Settings.MoveConfig == null)
                QLog.Warning("MoveConfig 未配置，移动模块可能无法正常运行");
            else if (Settings.MoveConfig.StateClipCount != PlayerMoveConfigSO.REQUIRED_STATE_CLIP_COUNT)
                QLog.Error("MoveConfig 必须按 Idle、Walk、Run、Sprint 顺序配置四段动画");
            else if (Settings.MoveConfig.SprintRunClipData == null || Settings.MoveConfig.SprintRunClipData.StateClip == null)
                QLog.Error("MoveConfig 未配置 SprintRun 动画，疾跑无法正常播放");

            if (Settings.InputConfig == null)
                QLog.Warning("InputConfig 未配置，Shift 短按/长按将无法正常解释");

            if (Settings.DodgeConfig == null)
                QLog.Warning("DodgeConfig 未配置，闪避可能无法正常运行");
            else if (Settings.DodgeConfig.StateClipCount == 0)
                QLog.Error("DodgeConfig 未配置任何动画段落，闪避无法运行");

            if (Settings.DamageConfig == null)
                QLog.Warning("DamageConfig 未配置，玩家无法接收伤害");

            if (Settings.StatsConfig == null)
                QLog.Warning("StatsConfig 未配置，玩家生命初始化无法正常运行");

            if (Settings.NormalAttackConfig == null)
                QLog.Warning("NormalAttackConfig 未配置，普通攻击将无法正常进入");
            else if (Settings.NormalAttackConfig.StepCount == 0)
                QLog.Error("NormalAttackConfig 未配置任何动画段落，普通攻击无法运行");

            if (Settings.AudioConfig == null)
                QLog.Warning("AudioConfig 未配置，玩家动画事件音效将不会播放");

            if (Settings.ViewConfig == null)
                QLog.Warning("ViewConfig 未配置，视角模块可能无法正常运行");
        }

        // 接收 CharacterDamageReceiver 转发的伤害并中断当前技能
        private void HandleDamageReceived(Module.Combat.Damage.DamageData damageData)
        {
            if (m_damageController == null || !m_damageController.TryTakeDamage(damageData))
                return;

            m_skillController.Close();
            if (m_context.Damage.IsDead)
                EventManager.PublishEvent(EventDefines.PlayerDied);
        }

        // 恢复玩家生命并允许状态机退出死亡状态
        private void HandlePlayerRetryRequested()
        {
            m_damageController.RestoreFullHealth();
        }

        // 设置 GM 专用无敌状态
        public void SetGmInvincible(bool isEnabled)
        {
            m_damageController.SetGmInvincible(isEnabled);
        }

        // 通过 GM 恢复玩家全部生命
        public void RestoreFullHealth()
        {
            m_damageController.RestoreFullHealth();
        }

    }
}

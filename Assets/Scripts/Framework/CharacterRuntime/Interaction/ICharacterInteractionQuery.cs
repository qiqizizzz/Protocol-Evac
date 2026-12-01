/*
* ┌──────────────────────────────────┐
* │  描    述: 角色世界交互查询接口，统一提供交互原点、水平朝向与遮挡层
* │  类    名: ICharacterInteractionQuery.cs
* │  创    建: By qiqizizzz
* └──────────────────────────────────┘
*/

using UnityEngine;

namespace Framework.Character.Runtime.Interaction
{
    /// <summary>
    /// 定义角色向世界交互系统提供查询参数的统一入口
    /// </summary>
    public interface ICharacterInteractionQuery
    {
        /// <summary>
        /// 解析世界交互查询的胸口原点、相机水平朝向与遮挡层
        /// </summary>
        /// <param name="origin">角色胸口高度的世界坐标</param>
        /// <param name="forward">相机去掉俯仰后的水平朝向</param>
        /// <param name="obstacleMask">墙体遮挡检测层</param>
        void ResolveInteractionQuery(out Vector3 origin, out Vector3 forward, out LayerMask obstacleMask);
    }
}

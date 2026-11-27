using System;
using System.ComponentModel.DataAnnotations;

namespace Northtropic.Models.GameRun
{
    public enum UnlockItemType
    {
        Navigator = 0,
        Skin = 1,
        Protocol = 2,
        Badge = 3
    }

    /// <summary>
    /// 用户已解锁的领航员 / 终端皮肤 / 高阶战术协议 / 勋章 (UserId + ItemType + ItemCode 唯一)。
    /// </summary>
    public class UserUnlockItem
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();

        public Guid UserId { get; set; }

        public UnlockItemType ItemType { get; set; } = UnlockItemType.Protocol;

        [MaxLength(64)]
        public string ItemCode { get; set; } = string.Empty;

        public DateTime UnlockedAt { get; set; } = DateTime.Now;
    }
}

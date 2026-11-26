using System;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Northtropic.Data;
using Northtropic.Models;
using Northtropic.Services;
using Xunit;

namespace Northtropic.Tests
{
    /// <summary>
    /// 阶段一安全加固回归测试：会话令牌伪造、演示账号免密登录、越权写配置、短信验证码绕过/暴力破解、种子数据角色一致性。
    /// </summary>
    public class SecurityHardeningPhase1Tests
    {
        private static UserSessionService CreateProtectedService(AppDbContext context, IDataProtectionProvider provider)
            => new UserSessionService(context, new HttpClient(), null, provider);

        private static async Task<User> AddUserAsync(AppDbContext context, UserRole role, string phone, UserAccountStatus status = UserAccountStatus.Approved)
        {
            var user = new User
            {
                Id = Guid.NewGuid(),
                Username = $"用户{phone}",
                Role = role,
                PhoneNumber = phone,
                AccountStatus = status
            };
            context.Users.Add(user);
            await context.SaveChangesAsync();
            return user;
        }

        [Fact]
        public async Task RestoreSession_WithDataProtector_AcceptsProtectedTokenButRejectsForgedPlainToken()
        {
            var (context, connection) = TestDbContextFactory.CreateInMemoryContext();
            using (connection)
            using (context)
            {
                var provider = new EphemeralDataProtectionProvider();
                var student = await AddUserAsync(context, UserRole.Student, "13911110001");
                var admin = await context.Users.FirstAsync(u => u.Role == UserRole.SuperAdmin);

                var issuer = CreateProtectedService(context, provider);
                var goodToken = issuer.GenerateSessionToken(student.Id);

                var okSession = CreateProtectedService(context, provider);
                var (ok, restored) = await okSession.RestoreSessionFromTokenAsync(goodToken);
                Assert.True(ok);
                Assert.Equal(student.Id, restored!.Id);

                // 攻击者伪造的明文 Base64 超管令牌必须被拒绝
                var payload = $"{admin.Id:D}:{DateTime.UtcNow.AddDays(1).Ticks}";
                var forged = "plain_" + Convert.ToBase64String(Encoding.UTF8.GetBytes(payload));
                var attackSession = CreateProtectedService(context, provider);
                var (forgedOk, forgedUser) = await attackSession.RestoreSessionFromTokenAsync(forged);

                Assert.False(forgedOk);
                Assert.Null(forgedUser);
                Assert.False(attackSession.IsAuthenticated);
            }
        }

        [Theory]
        [InlineData(UserAccountStatus.PendingApproval)]
        [InlineData(UserAccountStatus.Rejected)]
        public async Task RestoreSession_WhenAccountNotApproved_IsRejected(UserAccountStatus status)
        {
            var (context, connection) = TestDbContextFactory.CreateInMemoryContext();
            using (connection)
            using (context)
            {
                var provider = new EphemeralDataProtectionProvider();
                var user = await AddUserAsync(context, UserRole.Student, "139111100" + (int)status + "2", status);

                var issuer = CreateProtectedService(context, provider);
                var token = issuer.GenerateSessionToken(user.Id);

                var session = CreateProtectedService(context, provider);
                var (ok, restored) = await session.RestoreSessionFromTokenAsync(token);

                Assert.False(ok);
                Assert.Null(restored);
                Assert.False(session.IsAuthenticated);
            }
        }

        [Fact]
        public async Task QuickLoginDemoUser_InProductionMode_IsRejectedForAdminAndStudent()
        {
            var (context, connection) = TestDbContextFactory.CreateInMemoryContext();
            using (connection)
            using (context)
            {
                var admin = await context.Users.FirstAsync(u => u.Role == UserRole.SuperAdmin);
                admin.PhoneNumber = "13987654321"; // 非默认超管手机号 => 正式模式
                await context.SaveChangesAsync();

                var service = new UserSessionService(context, new HttpClient());
                Assert.True(await service.IsProductionModeAsync());

                var (adminOk, _, adminMsg) = await service.QuickLoginDemoUserAsync("Admin");
                var (studentOk, _, studentMsg) = await service.QuickLoginDemoUserAsync("Student");

                Assert.False(adminOk);
                Assert.False(studentOk);
                Assert.Contains("已停用", adminMsg);
                Assert.Contains("已停用", studentMsg);
                Assert.False(service.IsAuthenticated);
            }
        }

        [Fact]
        public async Task UpdateUserSettings_NonAdminCannotModifyOtherUsersConfig()
        {
            var (context, connection) = TestDbContextFactory.CreateInMemoryContext();
            using (connection)
            using (context)
            {
                var admin = await context.Users.FirstAsync(u => u.Role == UserRole.SuperAdmin);
                admin.LlmApiKey = "original-admin-key";
                await context.SaveChangesAsync();
                var student = await AddUserAsync(context, UserRole.Student, "13911110003");

                var service = new UserSessionService(context, new HttpClient());
                var (switched, _, _) = await service.SwitchUserAsync(student.Id);
                Assert.True(switched);

                var tampered = new User { Id = admin.Id, LlmApiKey = "hacked-key", LlmBaseUrl = "https://evil.example", LlmModelName = "x" };
                var result = await service.UpdateUserSettingsAsync(tampered);

                Assert.False(result);
                context.ChangeTracker.Clear();
                var reloaded = await context.Users.AsNoTracking().FirstAsync(u => u.Id == admin.Id);
                Assert.Equal("original-admin-key", reloaded.LlmApiKey);
            }
        }

        [Fact]
        public async Task SmsLogin_InProductionMode_RejectsDemoBypassCode()
        {
            var (context, connection) = TestDbContextFactory.CreateInMemoryContext();
            using (connection)
            using (context)
            {
                var admin = await context.Users.FirstAsync(u => u.Role == UserRole.SuperAdmin);
                admin.PhoneNumber = "13987654322"; // 正式模式
                await context.SaveChangesAsync();

                var service = new UserSessionService(context, new HttpClient());
                UserSessionService.ResetLoginAttempts("sms:13800000001");

                var result = await service.LoginOrRegisterWithSmsAsync("13800000001", "123456");

                Assert.False(result.Success);
                Assert.Null(result.User);
                Assert.Contains("无效或已过期", result.Message);
                UserSessionService.ResetLoginAttempts("sms:13800000001");
            }
        }

        [Fact]
        public async Task SmsLogin_RepeatedWrongCodes_TriggersLockout()
        {
            var (context, connection) = TestDbContextFactory.CreateInMemoryContext();
            using (connection)
            using (context)
            {
                const string phone = "13987650001";
                UserSessionService.ResetLoginAttempts("sms:" + phone);
                var service = new UserSessionService(context, new HttpClient());

                for (int i = 0; i < 5; i++)
                {
                    var r = await service.LoginOrRegisterWithSmsAsync(phone, "000000");
                    Assert.False(r.Success);
                }

                var locked = await service.LoginOrRegisterWithSmsAsync(phone, "000000");
                Assert.False(locked.Success);
                Assert.Contains("锁定", locked.Message);

                UserSessionService.ResetLoginAttempts("sms:" + phone);
            }
        }

        [Fact]
        public void DbInitializer_SeedRoles_ParentIs2222_StudentIs3333_AndBindingDirectionIsCorrect()
        {
            var (context, connection) = TestDbContextFactory.CreateInMemoryContext();
            using (connection)
            using (context)
            {
                DbInitializer.Initialize(context);

                var parentId = Guid.Parse("22222222-2222-2222-2222-222222222222");
                var studentId = Guid.Parse("33333333-3333-3333-3333-333333333333");

                var parent = context.Users.Find(parentId);
                var student = context.Users.Find(studentId);
                Assert.NotNull(parent);
                Assert.NotNull(student);
                Assert.Equal(UserRole.Parent, parent!.Role);
                Assert.Equal(UserRole.Student, student!.Role);

                Assert.True(context.StudentParentBindings.Any(b => b.ParentUserId == parentId && b.StudentUserId == studentId));
                Assert.False(context.StudentParentBindings.Any(b => b.ParentUserId == studentId && b.StudentUserId == parentId));
            }
        }
    }
}

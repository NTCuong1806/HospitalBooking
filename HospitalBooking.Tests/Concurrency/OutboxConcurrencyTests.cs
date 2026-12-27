using System.Reflection;
using HospitalBooking.Tests.Infrastructure;
using HospitalBooking.Web.BackgroundJobs;
using HospitalBooking.Web.Data;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HospitalBooking.Tests.Concurrency;

/// <summary>C05: hai OutboxDispatcher chạy song song, mỗi thông điệp chỉ gửi một lần.</summary>
public class OutboxConcurrencyTests : DbTestBase
{
    private readonly CountingHis _his = new();

    public OutboxConcurrencyTests(DbFixture fixture) : base(fixture) { }

    protected override IHisGateway? His => _his;

    [Fact]
    public async Task C05_Hai_dispatcher_song_song_moi_thong_diep_chi_gui_mot_lan()
    {
        var ids = await WithDbAsync(async db =>
        {
            var list = Enumerable.Range(0, 10).Select(i => new OutboxMessage
            {
                MessageId = Guid.NewGuid(),
                Type = OutboxType.HIS_APPOINTMENT,
                AggregateId = 1000 + i,
                Payload = "{\"Code\":\"C05-" + i + "\"}",
                Status = OutboxStatus.PENDING,
                NextAttemptAt = Clock.UtcNow,
                CreatedAt = Clock.UtcNow
            }).ToList();
            db.OutboxMessages.AddRange(list);
            await db.SaveChangesAsync();
            return list.Select(m => m.MessageId).ToHashSet();
        });

        // Chạy đúng một lượt xử lý lô (ProcessBatchAsync) của dispatcher, hai lượt song song.
        var method = typeof(OutboxDispatcher).GetMethod("ProcessBatchAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;
        for (int round = 0; round < 10; round++)
        {
            var d1 = Host.Get<OutboxDispatcher>();
            var d2 = Host.Get<OutboxDispatcher>();
            var t1 = (Task)method.Invoke(d1, new object[] { CancellationToken.None })!;
            var t2 = (Task)method.Invoke(d2, new object[] { CancellationToken.None })!;
            await Task.WhenAll(t1, t2);
        }

        foreach (var id in ids)
            Assert.Equal(1, _his.Calls.GetValueOrDefault(id));

        await WithDbAsync(async db =>
            Assert.Equal(ids.Count, await db.OutboxMessages.CountAsync(m => ids.Contains(m.MessageId) && m.Status == OutboxStatus.SENT)));
    }
}

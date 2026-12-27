using System.Text.Json;
using HospitalBooking.Web.Models.Entities;
using HospitalBooking.Web.Models.Enums;
using HospitalBooking.Web.Models.Interfaces;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace HospitalBooking.Web.Data.Seed;

public static class DbSeeder
{
    public static readonly string[] Roles = ["Admin", "Receptionist", "Doctor", "Patient"];

    public static async Task SeedAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<BookingDbContext>();
        var userManager = sp.GetRequiredService<UserManager<AppUser>>();
        var roleManager = sp.GetRequiredService<RoleManager<IdentityRole>>();
        var clock = sp.GetRequiredService<IClock>();

        await db.Database.MigrateAsync();
        await SeedRolesAsync(roleManager);
        var users = await SeedUsersAsync(userManager, clock);

        if (await db.Specialties.AnyAsync())
            return;

        var specialties = await SeedSpecialtiesAsync(db);
        var rooms = await SeedRoomsAsync(db);
        var doctors = await SeedDoctorsAsync(db, specialties, users["bacsi1@demo.local"].Id);
        var slots = await SeedSchedulesAndSlotsAsync(db, doctors, rooms, clock);
        var patients = await SeedPatientsAsync(db, users);
        await SeedAppointmentsPaymentsRefundsOutboxAsync(db, slots, patients, users["benhnhan1@demo.local"].Id, clock);
    }

    private static async Task SeedRolesAsync(RoleManager<IdentityRole> roleManager)
    {
        foreach (var role in Roles)
        {
            if (!await roleManager.RoleExistsAsync(role))
                await roleManager.CreateAsync(new IdentityRole(role));
        }
    }

    private static async Task<Dictionary<string, AppUser>> SeedUsersAsync(
        UserManager<AppUser> userManager, IClock clock)
    {
        var specs = new (string Email, string FullName, string Role)[]
        {
            ("admin@demo.local", "Quản trị viên Hệ thống", "Admin"),
            ("letan@demo.local", "Nhân viên Tiếp nhận", "Receptionist"),
            ("bacsi1@demo.local", "BS. Nguyễn Văn An", "Doctor"),
            ("benhnhan1@demo.local", "Nguyễn Thị Bình", "Patient"),
            ("benhnhan2@demo.local", "Trần Văn Cường", "Patient"),
            ("benhnhan3@demo.local", "Lê Thị Dung", "Patient"),
            ("benhnhan4@demo.local", "Phạm Minh Đức", "Patient"),
            ("benhnhan5@demo.local", "Hoàng Thị Hoa", "Patient")
        };

        var result = new Dictionary<string, AppUser>(StringComparer.OrdinalIgnoreCase);
        foreach (var (email, fullName, role) in specs)
        {
            var user = await userManager.FindByEmailAsync(email);
            if (user is null)
            {
                user = new AppUser
                {
                    UserName = email,
                    Email = email,
                    EmailConfirmed = true,
                    FullName = fullName,
                    IsActive = true,
                    CreatedAt = clock.UtcNow
                };
                var createRes = await userManager.CreateAsync(user, "Demo@12345");
                if (createRes.Succeeded)
                    await userManager.AddToRoleAsync(user, role);
            }
            result[email] = user;
        }
        return result;
    }

    private static async Task<List<Specialty>> SeedSpecialtiesAsync(BookingDbContext db)
    {
        var list = new List<Specialty>
        {
            new() { Name = "Nội tổng quát", Description = "Khám và điều trị các bệnh nội khoa tổng quát", ConsultationFee = 150000 },
            new() { Name = "Nhi", Description = "Chăm sóc và điều trị bệnh lý trẻ em", ConsultationFee = 200000 },
            new() { Name = "Sản", Description = "Khám thai, sản phụ khoa", ConsultationFee = 250000 },
            new() { Name = "Tim mạch", Description = "Khám, tầm soát và điều trị bệnh tim mạch", ConsultationFee = 350000 },
            new() { Name = "Da liễu", Description = "Điều trị các bệnh ngoài da và thẩm mỹ da", ConsultationFee = 200000 },
            new() { Name = "Tai Mũi Họng", Description = "Khám và nội soi Tai Mũi Họng", ConsultationFee = 200000 },
            new() { Name = "Mắt", Description = "Đo khúc xạ và điều trị bệnh lý mắt", ConsultationFee = 220000 },
            new() { Name = "Răng Hàm Mặt", Description = "Khám và điều trị răng hàm mặt", ConsultationFee = 250000 },
            new() { Name = "Thần kinh", Description = "Khám các bệnh lý thần kinh, đau đầu, mất ngủ", ConsultationFee = 350000 },
            new() { Name = "Chấn thương chỉnh hình", Description = "Khám cơ xương khớp và chấn thương", ConsultationFee = 400000 }
        };
        db.Specialties.AddRange(list);
        await db.SaveChangesAsync();
        return list;
    }

    private static async Task<List<Room>> SeedRoomsAsync(BookingDbContext db)
    {
        var list = Enumerable.Range(1, 12).Select(i => new Room
        {
            Code = $"P{100 + i}",
            Name = $"Phòng khám {100 + i}",
            Location = i <= 6 ? "Tầng 1 - Khu A" : "Tầng 2 - Khu A",
            IsActive = true
        }).ToList();

        db.Rooms.AddRange(list);
        await db.SaveChangesAsync();
        return list;
    }

    private static async Task<List<Doctor>> SeedDoctorsAsync(
        BookingDbContext db, List<Specialty> specialties, string bacSi1UserId)
    {
        var names = new[]
        {
            "Nguyễn Văn An", "Trần Thị Bảo", "Lê Hoàng Châu", "Phạm Quốc Dũng", "Hoàng Thị Giang",
            "Vũ Đình Hải", "Đặng Ngọc Hân", "Bùi Tiến Hùng", "Đỗ Thu Hương", "Ngô Minh Khang",
            "Dương Thị Lan", "Lý Quang Long", "Tạ Thị Mai", "Võ Thành Nam", "Trịnh Thị Nga",
            "Phan Văn Phong", "Hồ Thị Phương", "Mai Xuân Quân", "Cao Thị Quỳnh", "Đinh Trọng Sơn",
            "Lương Thị Thảo", "Chu Văn Thịnh", "Tô Thị Trang", "Kiều Anh Tuấn", "Nguyễn Hải Yến"
        };
        var titles = new[] { "BS", "ThS.BS", "TS.BS", "BSCKI", "BSCKII" };

        var doctors = new List<Doctor>();
        for (int i = 0; i < 25; i++)
        {
            doctors.Add(new Doctor
            {
                SpecialtyId = specialties[i % specialties.Count].Id,
                FullName = names[i],
                Title = titles[i % titles.Length],
                Phone = $"091{1000000 + i:D7}",
                Email = $"bacsi{i + 1}@demo.local",
                HisDoctorCode = $"BS{i + 1:D3}",
                UserId = i == 0 ? bacSi1UserId : null,
                IsActive = true
            });
        }
        db.Doctors.AddRange(doctors);
        await db.SaveChangesAsync();
        return doctors;
    }

    private static async Task<List<TimeSlot>> SeedSchedulesAndSlotsAsync(
        BookingDbContext db, List<Doctor> doctors, List<Room> rooms, IClock clock)
    {
        var startDay = clock.VnToday;
        var schedules = new List<WorkSchedule>();
        var allSlots = new List<TimeSlot>();

        for (int d = 0; d < 14; d++)
        {
            var date = startDay.AddDays(d);
            if (date.DayOfWeek == DayOfWeek.Sunday)
                continue;

            for (int docIdx = 0; docIdx < doctors.Count; docIdx++)
            {
                var doc = doctors[docIdx];
                var room = rooms[docIdx % rooms.Count];
                TimeOnly shiftStart, shiftEnd;

                if (docIdx < 12)
                {
                    shiftStart = new TimeOnly(7, 30);
                    shiftEnd = new TimeOnly(11, 30);
                }
                else if (docIdx < 24)
                {
                    shiftStart = new TimeOnly(13, 30);
                    shiftEnd = new TimeOnly(16, 30);
                }
                else
                {
                    shiftStart = new TimeOnly(17, 0);
                    shiftEnd = new TimeOnly(19, 40);
                }

                var ws = new WorkSchedule
                {
                    DoctorId = doc.Id,
                    RoomId = room.Id,
                    WorkDate = date,
                    StartTime = shiftStart,
                    EndTime = shiftEnd,
                    SlotMinutes = 20,
                    Status = WorkScheduleStatus.ACTIVE
                };
                schedules.Add(ws);
            }
        }

        db.WorkSchedules.AddRange(schedules);
        await db.SaveChangesAsync();

        int slotSeq = 0;
        foreach (var ws in schedules)
        {
            var cur = ws.StartTime;
            while (cur.AddMinutes(ws.SlotMinutes) <= ws.EndTime)
            {
                var next = cur.AddMinutes(ws.SlotMinutes);
                var startUtc = clock.FromVnTime(ws.WorkDate.ToDateTime(cur));
                var endUtc = clock.FromVnTime(ws.WorkDate.ToDateTime(next));

                allSlots.Add(new TimeSlot
                {
                    WorkScheduleId = ws.Id,
                    DoctorId = ws.DoctorId,
                    RoomId = ws.RoomId,
                    StartAt = startUtc,
                    EndAt = endUtc,
                    Status = SlotStatus.AVAILABLE,
                    Quota = (slotSeq % 10 < 7) ? SlotQuota.ONLINE : SlotQuota.SHARED
                });

                slotSeq++;
                cur = next;
            }
        }

        db.TimeSlots.AddRange(allSlots);
        await db.SaveChangesAsync();
        return allSlots;
    }

    private static async Task<List<Patient>> SeedPatientsAsync(
        BookingDbContext db, Dictionary<string, AppUser> users)
    {
        var patients = new List<Patient>();
        for (int i = 1; i <= 50; i++)
        {
            string? userId = i <= 5 && users.TryGetValue($"benhnhan{i}@demo.local", out var u) ? u.Id : null;
            patients.Add(new Patient
            {
                UserId = userId,
                FullName = userId is not null ? users[$"benhnhan{i}@demo.local"].FullName : $"Người bệnh Mẫu {i:D2}",
                DateOfBirth = new DateOnly(1975 + (i % 30), (i % 12) + 1, (i % 28) + 1),
                Gender = (Gender)(i % 3),
                Phone = $"09{10000000 + i:D8}",
                Email = userId is not null ? $"benhnhan{i}@demo.local" : $"patient{i}@demo.local",
                HisPatientCode = $"BN{i:D4}"
            });
        }

        db.Patients.AddRange(patients);
        await db.SaveChangesAsync();
        return patients;
    }

    private static async Task SeedAppointmentsPaymentsRefundsOutboxAsync(
        BookingDbContext db, List<TimeSlot> slots, List<Patient> patients,
        string patient1UserId, IClock clock)
    {
        var now = clock.UtcNow;
        var futureOnlineSlots = slots
            .Where(s => s.StartAt > now.AddHours(4) && s.Quota == SlotQuota.ONLINE)
            .Take(40)
            .ToList();

        if (futureOnlineSlots.Count < 30)
            return;

        var appointments = new List<Appointment>();
        var dateTag = clock.VnToday.ToString("yyyyMMdd");

        for (int i = 0; i < 30; i++)
        {
            var slot = futureOnlineSlots[i];
            var patient = patients[i % patients.Count];
            var status = i switch
            {
                < 18 => AppointmentStatus.CONFIRMED,
                < 24 => AppointmentStatus.CANCELLED,
                < 27 => AppointmentStatus.EXPIRED,
                _ => AppointmentStatus.SLOT_HELD
            };

            if (status == AppointmentStatus.CONFIRMED)
                slot.Status = SlotStatus.BOOKED;
            else if (status == AppointmentStatus.SLOT_HELD)
            {
                slot.Status = SlotStatus.HELD;
                slot.HeldByUserId = patient1UserId;
                slot.HeldUntil = now.AddMinutes(10);
            }

            appointments.Add(new Appointment
            {
                Code = $"LH{dateTag}-{i + 1:D4}",
                PatientId = patient.Id,
                TimeSlotId = slot.Id,
                Status = status,
                Channel = (Channel)(i % 4),
                Reason = "Khám định kỳ",
                CreatedAt = now.AddMinutes(-30 - i),
                CreatedByUserId = patient.UserId,
                ConfirmedAt = status == AppointmentStatus.CONFIRMED ? now.AddMinutes(-25) : null,
                CancelledAt = status == AppointmentStatus.CANCELLED ? now.AddMinutes(-10) : null,
                CancelReason = status == AppointmentStatus.CANCELLED ? "Bệnh nhân bận việc cá nhân" : null,
                CancelSource = status == AppointmentStatus.CANCELLED ? CancelSource.PATIENT : null,
                HoldExpiresAt = status == AppointmentStatus.SLOT_HELD ? now.AddMinutes(10) : null
            });
        }

        db.Appointments.AddRange(appointments);
        await db.SaveChangesAsync();

        // Payments cho lịch CONFIRMED và CANCELLED
        var payments = new List<Payment>();
        for (int i = 0; i < 24; i++)
        {
            var appt = appointments[i];
            var isRefunded = i is 18 or 19;
            var isPartial = i == 20;
            payments.Add(new Payment
            {
                AppointmentId = appt.Id,
                OrderCode = $"ORD{dateTag}{i + 1:D4}",
                Amount = 200000,
                Status = isRefunded ? PaymentStatus.REFUNDED : isPartial ? PaymentStatus.PARTIALLY_REFUNDED : PaymentStatus.SUCCESS,
                ProviderTxnId = $"TXN-SEED-{i + 1:D4}",
                CreatedAt = appt.CreatedAt,
                PaidAt = appt.CreatedAt.AddMinutes(2)
            });
        }
        // Thêm 1 payment FAILED
        payments.Add(new Payment
        {
            AppointmentId = appointments[24].Id,
            OrderCode = $"ORD{dateTag}0025",
            Amount = 200000,
            Status = PaymentStatus.FAILED,
            CreatedAt = appointments[24].CreatedAt
        });

        db.Payments.AddRange(payments);
        await db.SaveChangesAsync();

        // 3 Refunds mẫu: 1 SUCCESS 100%, 1 SUCCESS 50%, 1 FAILED
        db.Refunds.AddRange(
            new Refund
            {
                PaymentId = payments[18].Id,
                AppointmentId = appointments[18].Id,
                Amount = 200000,
                Percent = 100,
                Reason = RefundReason.PATIENT_CANCEL,
                Status = RefundStatus.SUCCESS,
                ProviderRefundId = "RF-SEED-0001",
                Attempts = 1,
                CreatedAt = now.AddMinutes(-10),
                ProcessedAt = now.AddMinutes(-9)
            },
            new Refund
            {
                PaymentId = payments[20].Id,
                AppointmentId = appointments[20].Id,
                Amount = 100000,
                Percent = 50,
                Reason = RefundReason.PATIENT_CANCEL,
                Status = RefundStatus.SUCCESS,
                ProviderRefundId = "RF-SEED-0002",
                Attempts = 1,
                CreatedAt = now.AddMinutes(-10),
                ProcessedAt = now.AddMinutes(-9)
            },
            new Refund
            {
                PaymentId = payments[21].Id,
                AppointmentId = appointments[21].Id,
                Amount = 200000,
                Percent = 100,
                Reason = RefundReason.HOSPITAL_CANCEL,
                Status = RefundStatus.FAILED,
                Attempts = 3,
                CreatedAt = now.AddMinutes(-10),
                LastError = "Cổng thanh toán giả lập từ chối hoàn tiền (RefundError)"
            }
        );

        // Outbox mẫu: SENT, PENDING, FAILED
        db.OutboxMessages.AddRange(
            new OutboxMessage
            {
                MessageId = Guid.NewGuid(),
                Type = OutboxType.HIS_APPOINTMENT,
                AggregateId = appointments[0].Id,
                Payload = JsonSerializer.Serialize(new { appointments[0].Code }),
                Status = OutboxStatus.SENT,
                Attempts = 1,
                NextAttemptAt = now,
                CreatedAt = now.AddMinutes(-20),
                SentAt = now.AddMinutes(-19)
            },
            new OutboxMessage
            {
                MessageId = Guid.NewGuid(),
                Type = OutboxType.SMS,
                AggregateId = appointments[1].Id,
                Payload = JsonSerializer.Serialize(new { appointments[1].Code, Content = "Xác nhận lịch khám" }),
                Status = OutboxStatus.PENDING,
                Attempts = 0,
                NextAttemptAt = now,
                CreatedAt = now.AddMinutes(-5)
            },
            new OutboxMessage
            {
                MessageId = Guid.NewGuid(),
                Type = OutboxType.HIS_APPOINTMENT,
                AggregateId = appointments[2].Id,
                Payload = JsonSerializer.Serialize(new { appointments[2].Code }),
                Status = OutboxStatus.FAILED,
                Attempts = 5,
                NextAttemptAt = now,
                CreatedAt = now.AddMinutes(-15),
                LastError = "HIS Simulator timeout"
            }
        );

        await db.SaveChangesAsync();
    }

    // ===== Chế độ nạp dữ liệu lớn cho đo hiệu năng: dotnet run -- --seed-large =====
    // 100.000 người bệnh, 500 bác sĩ, 5.000 lịch hẹn mỗi ngày trong 7 ngày (dữ liệu hoàn toàn giả).
    public const int LargePatients = 100_000;
    public const int LargeDoctors = 500;
    public const int LargeAppointmentsPerDay = 5_000;
    public const int LargeDays = 7;

    public static async Task SeedLargeAsync(IServiceProvider services, Action<string>? log = null)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<BookingDbContext>();
        var clock = sp.GetRequiredService<IClock>();
        db.ChangeTracker.AutoDetectChangesEnabled = false;
        void Log(string m) => log?.Invoke(m);

        if (await db.Patients.CountAsync() >= LargePatients)
        {
            Log("Dữ liệu lớn đã có, bỏ qua.");
            return;
        }

        // 1. Người bệnh
        var patientCount = await db.Patients.CountAsync();
        for (int start = patientCount; start < LargePatients; start += 5000)
        {
            var batch = new List<Patient>(5000);
            for (int i = start + 1; i <= Math.Min(start + 5000, LargePatients); i++)
            {
                batch.Add(new Patient
                {
                    FullName = $"Người bệnh Lớn {i:D6}",
                    DateOfBirth = new DateOnly(1950 + (i % 60), (i % 12) + 1, (i % 28) + 1),
                    Gender = (Gender)(i % 3),
                    Phone = $"09{20000000 + i % 80000000:D8}",
                    HisPatientCode = $"BL{i:D6}"
                });
            }
            db.Patients.AddRange(batch);
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
        }
        Log($"Người bệnh: {await db.Patients.CountAsync()}");

        // 2. Chuyên khoa, phòng, bác sĩ
        var specialtyIds = await db.Specialties.Select(s => s.Id).ToListAsync();
        var doctorCount = await db.Doctors.CountAsync();
        var newRooms = new List<Room>();
        var newDoctors = new List<Doctor>();
        for (int i = doctorCount + 1; i <= LargeDoctors; i++)
        {
            newRooms.Add(new Room { Code = $"L{i:D3}", Name = $"Phòng khám lớn {i:D3}", Location = "Khu mẫu", IsActive = true });
            newDoctors.Add(new Doctor
            {
                SpecialtyId = specialtyIds[i % specialtyIds.Count],
                FullName = $"Bác sĩ Mẫu {i:D3}",
                Title = "BS",
                Phone = $"092{i:D7}",
                Email = $"bsl{i}@demo.local",
                HisDoctorCode = $"BS{i:D3}",
                IsActive = true
            });
        }
        db.Rooms.AddRange(newRooms);
        db.Doctors.AddRange(newDoctors);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        Log($"Bác sĩ mới: {newDoctors.Count}");

        // 3. Lịch làm việc và khung giờ (ca sáng 07:30-11:30, 20 phút mỗi khung)
        var doctorRooms = await db.Doctors.AsNoTracking().Where(d => newDoctors.Select(n => n.HisDoctorCode).Contains(d.HisDoctorCode)).Select(d => new { d.Id, d.HisDoctorCode }).ToListAsync();
        var roomByCode = await db.Rooms.AsNoTracking().Where(r => r.Code.StartsWith("L")).ToDictionaryAsync(r => r.Code, r => r.Id);
        var startDay = clock.VnToday;
        var slotIdsByDay = new List<List<int>>();
        for (int d = 0; d < LargeDays; d++)
        {
            var date = startDay.AddDays(d);
            var schedules = doctorRooms.Select(x => new WorkSchedule
            {
                DoctorId = x.Id,
                RoomId = roomByCode["L" + x.HisDoctorCode![2..]],
                WorkDate = date,
                StartTime = new TimeOnly(7, 30),
                EndTime = new TimeOnly(11, 30),
                SlotMinutes = 20,
                Status = WorkScheduleStatus.ACTIVE
            }).ToList();
            db.WorkSchedules.AddRange(schedules);
            await db.SaveChangesAsync();

            var slots = new List<TimeSlot>(schedules.Count * 12);
            int seq = 0;
            foreach (var ws in schedules)
            {
                var cur = ws.StartTime;
                while (cur.AddMinutes(ws.SlotMinutes) <= ws.EndTime)
                {
                    var next = cur.AddMinutes(ws.SlotMinutes);
                    slots.Add(new TimeSlot
                    {
                        WorkScheduleId = ws.Id,
                        DoctorId = ws.DoctorId,
                        RoomId = ws.RoomId,
                        StartAt = clock.FromVnTime(ws.WorkDate.ToDateTime(cur)),
                        EndAt = clock.FromVnTime(ws.WorkDate.ToDateTime(next)),
                        Status = SlotStatus.AVAILABLE,
                        Quota = (seq++ % 10 < 7) ? SlotQuota.ONLINE : SlotQuota.SHARED
                    });
                    cur = next;
                }
            }
            for (int i = 0; i < slots.Count; i += 5000)
            {
                db.TimeSlots.AddRange(slots.Skip(i).Take(5000));
                await db.SaveChangesAsync();
            }
            db.ChangeTracker.Clear();
            slotIdsByDay.Add(slots.Select(s => s.Id).ToList());
            Log($"Ngày {d + 1}: {slots.Count} khung giờ");
        }

        // 4. Lịch hẹn: 5.000 lịch CONFIRMED mỗi ngày
        var patientIds = await db.Patients.AsNoTracking().Select(p => p.Id).ToListAsync();
        var now = clock.UtcNow;
        long apptSeq = 0;
        for (int d = 0; d < LargeDays; d++)
        {
            var take = slotIdsByDay[d].Take(LargeAppointmentsPerDay).ToList();
            for (int i = 0; i < take.Count; i += 5000)
            {
                var chunk = take.Skip(i).Take(5000).ToList();
                var appts = chunk.Select(slotId =>
                {
                    apptSeq++;
                    return new Appointment
                    {
                        Code = $"LX{apptSeq:D8}",
                        PatientId = patientIds[(int)(apptSeq % patientIds.Count)],
                        TimeSlotId = slotId,
                        Status = AppointmentStatus.CONFIRMED,
                        Channel = (Channel)(apptSeq % 4),
                        Reason = "Dữ liệu mẫu hiệu năng",
                        CreatedAt = now,
                        ConfirmedAt = now
                    };
                }).ToList();
                db.Appointments.AddRange(appts);
                await db.SaveChangesAsync();
                db.ChangeTracker.Clear();
                await db.TimeSlots.Where(t => chunk.Contains(t.Id)).ExecuteUpdateAsync(set => set.SetProperty(t => t.Status, SlotStatus.BOOKED));
            }
            Log($"Ngày {d + 1}: {take.Count} lịch hẹn");
        }
        Log("Hoàn tất nạp dữ liệu lớn.");
    }
}

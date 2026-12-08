using AeroFly.Web.Application.Common;
using AeroFly.Web.Domain.Enums;
using AeroFly.Web.Infrastructure.Data;
using AeroFly.Web.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using QRCoder;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace AeroFly.Web.Infrastructure.Services;

public sealed class QuestPdfTicketService : IPdfTicketService
{
    private readonly ApplicationDbContext _db;

    public QuestPdfTicketService(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<byte[]> GenerateBoardingPassPdfAsync(
        int bookingId,
        int requestingUserId,
        bool isAdminOrAgent,
        CancellationToken ct = default)
    {
        var booking = await _db.Bookings
            .AsNoTracking()
            .Include(b => b.User)
            .Include(b => b.Flight).ThenInclude(f => f.DepartureAirport)
            .Include(b => b.Flight).ThenInclude(f => f.ArrivalAirport)
            .Include(b => b.Tickets)
            .Include(b => b.Passengers).ThenInclude(p => p.FlightSeat)
            .Include(b => b.Passengers).ThenInclude(p => p.FlightSeatClass).ThenInclude(fsc => fsc.SeatClass)
            .FirstOrDefaultAsync(b => b.BookingId == bookingId, ct)
            ?? throw new NotFoundException("Booking not found.");

        if (!isAdminOrAgent && booking.UserId != requestingUserId)
            throw new ForbiddenException("You do not have permission to download tickets for this booking.");

        if (booking.Status is not (BookingStatus.Confirmed or BookingStatus.Completed))
            throw new DomainException("Boarding passes are only available for confirmed or completed bookings.");

        var qrPayload = $"AEROFLY|PNR:{booking.PNR}|FLT:{booking.Flight.FlightNum}|DEP:{booking.Flight.DepartureAirport.IataCode}|ARR:{booking.Flight.ArrivalAirport.IataCode}|UTC:{booking.Flight.DepartureTimeUtc:yyyyMMddHHmm}";
        using var qrGenerator = new QRCodeGenerator();
        using var qrData = qrGenerator.CreateQrCode(qrPayload, QRCodeGenerator.ECCLevel.Q);
        var pngQr = new PngByteQRCode(qrData);
        var qrBytes = pngQr.GetGraphic(8);

        var pdfBytes = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(28);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(x => x.FontSize(10).FontColor(Colors.Grey.Darken4));

                page.Header().Background("#0A1628").Padding(16).Row(row =>
                {
                    row.RelativeItem().Column(col =>
                    {
                        col.Item().Text("AEROFLY ELECTRONIC BOARDING PASS").FontSize(16).Bold().FontColor(Colors.White);
                        col.Item().Text($"PNR: {booking.PNR} | Flight: {booking.Flight.FlightNum}")
                            .FontSize(11).FontColor(Colors.Blue.Lighten3);
                    });

                    row.ConstantItem(90).AlignRight().Text(booking.Status.ToString().ToUpperInvariant())
                        .FontSize(11).Bold().FontColor(Colors.Green.Lighten2);
                });

                page.Content().PaddingVertical(18).Column(col =>
                {
                    col.Spacing(14);

                    // Route & Schedule Summary
                    col.Item().Border(1).BorderColor(Colors.Grey.Lighten2).Padding(14).Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text("DEPARTURE").FontSize(8).Bold().FontColor(Colors.Grey.Medium);
                            c.Item().Text($"{booking.Flight.DepartureAirport.IataCode} - {booking.Flight.DepartureAirport.City}").FontSize(14).Bold();
                            c.Item().Text(booking.Flight.DepartureAirport.Name).FontSize(9);
                            c.Item().Text($"{booking.Flight.DepartureTimeUtc:dd MMM yyyy HH:mm} UTC").Bold();
                        });

                        row.ConstantItem(60).AlignCenter().AlignMiddle().Text("--->").FontSize(14).Bold().FontColor(Colors.Blue.Darken2);

                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text("ARRIVAL").FontSize(8).Bold().FontColor(Colors.Grey.Medium);
                            c.Item().Text($"{booking.Flight.ArrivalAirport.IataCode} - {booking.Flight.ArrivalAirport.City}").FontSize(14).Bold();
                            c.Item().Text(booking.Flight.ArrivalAirport.Name).FontSize(9);
                            c.Item().Text($"{booking.Flight.ArrivalTimeUtc:dd MMM yyyy HH:mm} UTC").Bold();
                        });
                    });

                    // Passenger & Seat Table
                    col.Item().Text("PASSENGERS & TICKETS").FontSize(11).Bold().FontColor("#0A1628");
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(cols =>
                        {
                            cols.RelativeColumn(3);
                            cols.RelativeColumn(2);
                            cols.RelativeColumn(2);
                            cols.RelativeColumn(1.5f);
                            cols.RelativeColumn(2.5f);
                        });

                        table.Header(header =>
                        {
                            header.Cell().Background("#0A1628").Padding(6).Text("Passenger").FontColor(Colors.White).Bold();
                            header.Cell().Background("#0A1628").Padding(6).Text("Passport").FontColor(Colors.White).Bold();
                            header.Cell().Background("#0A1628").Padding(6).Text("Class").FontColor(Colors.White).Bold();
                            header.Cell().Background("#0A1628").Padding(6).Text("Seat").FontColor(Colors.White).Bold();
                            header.Cell().Background("#0A1628").Padding(6).Text("Ticket #").FontColor(Colors.White).Bold();
                        });

                        foreach (var p in booking.Passengers)
                        {
                            var ticket = booking.Tickets.FirstOrDefault(t => t.PassengerId == p.PassengerId);
                            var seatNum = ticket?.SeatNum ?? p.FlightSeat?.SeatNumber ?? "TBD";
                            var className = p.FlightSeatClass?.SeatClass?.ClassName ?? "Economy";

                            table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten3).Padding(6).Text(p.FullName);
                            table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten3).Padding(6).Text(PiiMasker.MaskPassport(p.PassportNumber));
                            table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten3).Padding(6).Text(className);
                            table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten3).Padding(6).Text(seatNum).Bold();
                            table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten3).Padding(6).Text(ticket?.TicketNumber ?? "PENDING");
                        }
                    });

                    // Payment & QR Code Block
                    col.Item().PaddingTop(10).Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text("BOOKING & PAYMENT SUMMARY").FontSize(10).Bold();
                            c.Item().Text($"Booked By: {booking.User.FullName}");
                            c.Item().Text($"Issued (UTC): {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC");
                            c.Item().Text($"Total Paid: {booking.TotalPrice:N2} {booking.Currency}").Bold();
                        });

                        row.ConstantItem(115).AlignRight().Column(c =>
                        {
                            c.Item().Width(100).Height(100).Image(qrBytes);
                            c.Item().AlignCenter().Text(booking.PNR).FontSize(8).Bold();
                        });
                    });
                });

                page.Footer().AlignCenter().Text(txt =>
                {
                    txt.Span("AeroFly Airlines • Electronic Ticket • All times in UTC");
                });
            });
        }).GeneratePdf();

        return pdfBytes;
    }
}

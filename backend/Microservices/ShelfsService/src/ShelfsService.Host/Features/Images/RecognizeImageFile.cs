using Clothing;
using FastEndpoints;
using Grpc.Core;
using ShelfsService.Extentions;
using ShelfsService.src.ShelfsService.Common;
using ShelfsService.src.ShelfsService.Common.Interfaces;

namespace ShelfsService.src.ShelfsService.Host.Features.Items
{
    public sealed class HttpRecognizeImageFileRequest
    {
        public IFormFile? Image { get; set; }
    }

    /// <summary>
    /// Розпізнає атрибути одягу на фото, яке ще не збережене (знімок з камери або щойно обраний файл).
    /// </summary>
    internal sealed class RecognizeImageFile : Endpoint<HttpRecognizeImageFileRequest>
    {
        // Фото з камери телефона рідко більші за 10 МБ; більший файл не відправляємо в аналізатор
        private const long MaxImageBytes = 15 * 1024 * 1024;

        private readonly IImageAnalyzer _imageAnalyzer;

        public RecognizeImageFile(IImageAnalyzer imageAnalyzer)
        {
            _imageAnalyzer = imageAnalyzer;
        }

        public override void Configure()
        {
            Post(ApiRoutes.RecognizeImageFile);
            AllowFileUploads();
            // Потрібен токен
        }

        public override async Task HandleAsync(HttpRecognizeImageFileRequest req, CancellationToken ct)
        {
            if (User.GetUserId() == Guid.Empty)
            {
                await Send.UnauthorizedAsync(ct);
                return;
            }

            var image = req.Image;
            if (image is null || image.Length == 0)
            {
                AddError("Image file is required.");
                await Send.ErrorsAsync(cancellation: ct);
                return;
            }

            if (image.Length > MaxImageBytes)
            {
                AddError($"Image must not exceed {MaxImageBytes / (1024 * 1024)} MB.");
                await Send.ErrorsAsync(cancellation: ct);
                return;
            }

            if (!string.IsNullOrEmpty(image.ContentType) && !image.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            {
                AddError("Only image files can be recognized.");
                await Send.ErrorsAsync(cancellation: ct);
                return;
            }

            byte[] imageBytes;
            using (var ms = new MemoryStream())
            {
                await image.CopyToAsync(ms, ct);
                imageBytes = ms.ToArray();
            }

            try
            {
                AnalyzeClothingResponse response = await _imageAnalyzer.AnalyzeAsync(imageBytes);
                await Send.OkAsync(response, ct);
            }
            catch (RpcException ex)
            {
                var response = new AnalyzeClothingResponse
                {
                    Success = false,
                    ErrorMessage = $"gRPC Error: {ex.Status.Detail} (StatusCode: {ex.StatusCode})"
                };
                await Send.OkAsync(response, ct);
            }
        }
    }
}

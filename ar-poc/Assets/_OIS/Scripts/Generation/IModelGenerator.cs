using System;
using System.Threading;
using System.Threading.Tasks;

namespace OIS.Generation
{
    public interface IModelGenerator
    {
        Task<GeneratedModel> GenerateAsync(
            GenerationRequest request,
            IProgress<float> progress,
            CancellationToken ct);
    }
}

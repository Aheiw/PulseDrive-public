using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PulseDrive.Core.Profiles;
using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Devices.Aula
{
    public sealed class F87ProWiredKeyAssignmentResult
    {
        internal F87ProWiredKeyAssignmentResult(
            int appliedKeyCount,
            string candidateReportPath)
        {
            AppliedKeyCount = appliedKeyCount;
            CandidateReportPath = candidateReportPath;
        }

        public int AppliedKeyCount { get; private set; }
        public string CandidateReportPath { get; private set; }
    }

    public sealed class F87ProWiredKeyAssignmentException : IOException
    {
        internal F87ProWiredKeyAssignmentException(
            string candidateReportPath,
            Exception innerException)
            : base(
                "Windows did not confirm the keybind SET_REPORT call; device state is unknown.",
                innerException)
        {
            CandidateReportPath = candidateReportPath;
        }

        public string CandidateReportPath { get; private set; }
    }

    public sealed class F87ProWiredKeyAssignmentService
    {
        private readonly IHidFeatureReportTransport _transport;
        private readonly string _candidateDirectory;

        public F87ProWiredKeyAssignmentService(
            IHidFeatureReportTransport transport,
            string candidateDirectory)
        {
            if (transport == null)
            {
                throw new ArgumentNullException("transport");
            }
            if (String.IsNullOrWhiteSpace(candidateDirectory))
            {
                throw new ArgumentException(
                    "A local candidate report directory is required.",
                    "candidateDirectory");
            }

            _transport = transport;
            _candidateDirectory = candidateDirectory;
        }

        public async Task<F87ProWiredKeyAssignmentResult> ApplyDraftAsync(
            HidEndpoint endpoint,
            F87KeyAssignmentDraft draft,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            F87ProWiredReadService.ValidateEndpoint(endpoint);
            if (timeout <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException("timeout");
            }
            int appliedKeyCount;
            byte[] report = F87ProWiredKeyAssignmentCodec.CreateDraftReport(
                draft,
                out appliedKeyCount);
            string candidatePath = SaveCandidateReport(report);
            try
            {
                using (await DeviceTransactionGate.AcquireAsync(
                    endpoint,
                    timeout,
                    cancellationToken).ConfigureAwait(false))
                {
                    await _transport.SetFeatureReportAsync(
                        endpoint,
                        report,
                        timeout,
                        cancellationToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception error)
            {
                throw new F87ProWiredKeyAssignmentException(
                    candidatePath,
                    error);
            }

            return new F87ProWiredKeyAssignmentResult(
                appliedKeyCount,
                candidatePath);
        }

        private string SaveCandidateReport(byte[] report)
        {
            Directory.CreateDirectory(_candidateDirectory);
            string path = Path.Combine(
                _candidateDirectory,
                String.Format(
                    CultureInfo.InvariantCulture,
                    "aula-f87pro-wired-key-candidate-{0:yyyyMMdd-HHmmssfff}-{1}.bin",
                    DateTime.Now,
                    Guid.NewGuid().ToString("N").Substring(0, 8)));
            File.WriteAllBytes(path, report);
            return path;
        }
    }
}

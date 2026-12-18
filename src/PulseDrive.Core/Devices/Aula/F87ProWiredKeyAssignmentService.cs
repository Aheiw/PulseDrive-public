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
            int matrixSlot,
            string candidateReportPath)
        {
            MatrixSlot = matrixSlot;
            CandidateReportPath = candidateReportPath;
        }

        public int MatrixSlot { get; private set; }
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

        public async Task<F87ProWiredKeyAssignmentResult> ApplySingleKeyAsync(
            HidEndpoint endpoint,
            F87KeyAssignmentLayer layer,
            int keyNumber,
            F87KeyAssignment assignment,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            F87ProWiredReadService.ValidateEndpoint(endpoint);
            if (timeout <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException("timeout");
            }
            if (layer != F87KeyAssignmentLayer.Key)
            {
                throw new NotSupportedException(
                    "Only a factory-template-based KEY layer candidate is supported.");
            }
            if (!F87ProWiredKeyAssignmentCodec.CanApply(keyNumber, assignment))
            {
                throw new NotSupportedException(
                    "Only supported basic keys on unlocked physical keys can be written.");
            }

            byte[] report = F87ProWiredKeyAssignmentCodec.Apply(
                F87ProWiredKeyAssignmentCodec.CreateFactoryBaseReport(),
                layer,
                keyNumber,
                assignment);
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
                F87ProWiredKeyAssignmentCodec.GetMatrixSlot(keyNumber),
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

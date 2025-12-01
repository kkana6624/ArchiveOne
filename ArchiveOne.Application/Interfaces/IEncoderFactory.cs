using ArchiveOne.Application.DTOs;

namespace ArchiveOne.Application.Interfaces;

public interface IEncoderFactory
{
    IEncoder Create(EncoderSettings settings);
}
